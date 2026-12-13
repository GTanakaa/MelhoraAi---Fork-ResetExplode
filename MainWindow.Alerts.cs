using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Threading;
using LibreHardwareMonitor.Hardware;
using Forms = System.Windows.Forms;

namespace ResetExplode;

/// <summary>
/// Alertas em segundo plano, com a janela aberta ou escondida perto do relógio. Para ficar leve: a temperatura só é lida quando o PC
/// está em uso pesado (tela cheia, Modo jogo ativo ou CPU acima de 50%); quedas e erros de hardware a cada 30 min; discos a cada 12 h.
/// O aviso é a notificação do próprio Windows (fica na central de notificações; clicar abre a página certa).
/// </summary>
public partial class MainWindow
{
    private readonly AlertRules _alerts = new();
    private DispatcherTimer? _alertTimer;
    private string? _alertNav;
    private DateTime _nextCrashCheck, _nextDiskCheck;
    private long _cpuIdle0, _cpuTotal0;
    private bool _alertBusy, _alertWarm;

    [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);

    private void InitAlerts()
    {
        // espera o Windows terminar de iniciar antes de ler o registro de eventos e os discos
        _nextCrashCheck = DateTime.Now.AddSeconds(90);
        _nextDiskCheck = DateTime.Now.AddMinutes(3);
        _alertTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _alertTimer.Tick += async (_, _) => await AlertTickAsync();
        if (_settings.AlertsEnabled || _settings.MaintenanceEnabled) _alertTimer.Start();
        _tray!.BalloonTipClicked += (_, _) =>
        {
            ShowFromTray();
            if (_alertNav == UpdateNav) { _ = AskUpdateAsync(); return; } // aviso de versão nova
            if (_alertNav != null && FindName(_alertNav) is RadioButton nav) nav.IsChecked = true;
        };
    }

    private void SetAlerts(bool on)
    {
        _settings.AlertsEnabled = on;
        SyncAlertTimer();
    }

    private void SetMaintenance(bool on)
    {
        _settings.MaintenanceEnabled = on;
        SyncAlertTimer();
    }

    /// <summary>O mesmo timer leve serve aos alertas e à manutenção mensal: para só quando os dois estão desligados.</summary>
    private void SyncAlertTimer()
    {
        try { _settings.Save(); } catch { }
        if (_settings.AlertsEnabled || _settings.MaintenanceEnabled) _alertTimer?.Start(); else _alertTimer?.Stop();
    }

    /// <summary>Uso total da CPU (%) desde a chamada anterior. Custa uma chamada ao Windows, sem sensores.</summary>
    private double CpuBusy()
    {
        if (!GetSystemTimes(out long idle, out long kernel, out long user)) return 0;
        long total = kernel + user; // o tempo de kernel já inclui o ocioso
        double busy = _cpuTotal0 == 0 || total == _cpuTotal0 ? 0 : 100 * (1 - (double)(idle - _cpuIdle0) / (total - _cpuTotal0));
        _cpuIdle0 = idle;
        _cpuTotal0 = total;
        return busy;
    }

    /// <summary>Jogo ou programa em tela cheia (inclusive sem borda) ou apresentação.</summary>
    private static bool Fullscreen() => SHQueryUserNotificationState(out int s) == 0 && s is 2 or 3 or 4;

    private async Task AlertTickAsync()
    {
        if (_alertBusy) return;
        _alertBusy = true;
        try
        {
            var found = new List<AlertMsg>();
            double cpu = CpuBusy();
            // Testes e benchmarks do próprio app esquentam de propósito: lá a temperatura já aparece na tela
            bool heavy = (IsVisible || _gm != null || Fullscreen() || cpu >= 50) && !TestRunning && !BenchRunning;
            // manutenção: só com o PC tranquilo (nada de tela cheia, jogo, teste ou CPU alta)
            Add(await MaintenanceTickAsync(_gm != null || Fullscreen() || cpu >= 50 || TestRunning || BenchRunning));
            if (!_settings.AlertsEnabled) { if (found.Count > 0) ShowAlert(found); return; } // alertas desligados: só a manutenção
            if (heavy)
            {
                if (!_hwLoaded) await EnsureHardwareLoadedAsync();
                else if (!IsVisible && !NeedsLive) _monitor.Refresh(); // escondido, o timer de 1 s não lê os sensores
                if (!IsVisible && !NeedsLive) RecordTemp(); // com a janela aberta quem grava é o timer de 1 s
                var now = DateTime.Now;
                Add(_alerts.Temp("cpu", "Processador", _monitor.CpuTemperature, AlertRules.CpuLimit, now,
                    "Acima disso ele reduz o clock e o desempenho cai. Confira poeira, ventoinhas do gabinete e a pasta térmica.", "NavSensors"));
                Add(_alerts.Temp("gpu", "Placa de vídeo", MainGpuTemp(), AlertRules.GpuLimit, now,
                    "Acima disso a placa reduz o clock e o FPS cai. Clique para ver o passo a passo de \"Esquenta demais\" no Assistente UV/OC.", "NavTune"));
                if (!IsVisible) _alertWarm = true;
                Add(_alerts.Temp("hotspot", "Ponto mais quente da placa de vídeo", GpuRow(SensorType.Temperature, "GPU Hot Spot")?.RawValue, AlertRules.HotspotLimit, now,
                    "O hot spot muito acima da temperatura normal costuma ser pasta térmica seca ou mal espalhada. Veja \"Esquenta demais\" no Assistente UV/OC.", "NavTune"));
            }

            else if (_alertWarm && !IsVisible && !NeedsLive)
            {
                _alertWarm = false;
                TrimMemory(); // acabou o uso pesado com a janela escondida: devolve a memória dos sensores
            }

            if (DateTime.Now >= _nextCrashCheck)
            {
                _nextCrashCheck = DateTime.Now.AddMinutes(30);
                DateTime since = _settings.AlertsCheckedAt ?? DateTime.Now.AddDays(-1), checkedAt = DateTime.Now;
                var (crash, hw) = await Task.Run(() =>
                {
                    AlertMsg? c = null, h = null;
                    try { c = AlertRules.Crashes(CrashDiagnostics.CrashesSince(since), since); } catch { }
                    try { h = AlertRules.Hardware(OcCheck.ErrorsSince(since)); } catch { }
                    return (c, h);
                });
                Add(crash);
                Add(hw);
                _settings.AlertsCheckedAt = checkedAt;
                try { _settings.Save(); } catch { }
            }

            if (DateTime.Now >= _nextDiskCheck)
            {
                _nextDiskCheck = DateTime.Now.AddHours(12);
                var sensors = _monitor.IsOpen ? _monitor.Rows.ToList() : null;
                var cards = await Task.Run(() => { try { return DiskHealth.Read(sensors); } catch { return new List<DiskHealthCard>(); } });
                int before = _settings.AlertedDisks.Count;
                Add(AlertRules.Disks(cards, _settings.AlertedDisks));
                if (_settings.AlertedDisks.Count != before) { try { _settings.Save(); } catch { } }
            }

            if (found.Count > 0) ShowAlert(found);

            void Add(AlertMsg? a) { if (a != null) found.Add(a); }
        }
        finally { _alertBusy = false; }
    }

    private void ShowAlert(List<AlertMsg> list)
    {
        var a = list[0];
        foreach (var x in list) AddEvent("", x.Title, x.Text, "alerta");
        string text = list.Count == 1 ? a.Text : $"{a.Text} Mais: {string.Join("; ", list.Skip(1).Select(x => x.Title))}.";
        _alertNav = a.Nav;
        // limites da notificação do Windows: 63 caracteres no título, 255 no texto
        static string Cut(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";
        _tray?.ShowBalloonTip(15000, Cut(a.Title, 63), Cut(text, 255), Forms.ToolTipIcon.Warning);
    }
}
