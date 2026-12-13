using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace ResetExplode;

/// <summary>
/// Ícone perto do relógio. Fechar no X esconde a janela; escondido, o app fica leve: sem leitura de sensores nem captura de FPS,
/// a não ser que o overlay, uma sessão de jogo, um teste ou um benchmark precisem deles. O Modo jogo continua vigiando.
/// </summary>
public partial class MainWindow
{
    /// <summary>Mensagem que uma segunda cópia do app manda para esta janela aparecer (ela pode estar escondida).</summary>
    internal static readonly int ShowMeMessage = RegisterWindowMessage("MelhoraAi.ShowWindow");

    private Forms.NotifyIcon? _tray;
    private bool _exiting, _hwLoaded, _framesPaused;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int RegisterWindowMessage(string name);
    [DllImport("psapi.dll")] private static extern bool EmptyWorkingSet(IntPtr process);

    private bool NeedsLive => ChkOverlay.IsChecked == true || _bnSession != null || TestRunning || BenchRunning || _gpuBenchActive;

    private void InitTray()
    {
        var menu = new Forms.ContextMenuStrip();
        var open = new Forms.ToolStripMenuItem("Abrir o Melhora Aí", null, (_, _) => ShowFromTray());
        open.Font = new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold);
        var gm = new Forms.ToolStripMenuItem("Modo jogo automático", null, async (_, _) =>
        {
            GmChk.IsChecked = !_settings.AutoGameMode;
            await SetAutoGameModeAsync(GmChk.IsChecked == true);
        });
        var alerts = new Forms.ToolStripMenuItem("Alertas (temperatura, quedas, disco)", null, (_, _) => SetAlerts(!_settings.AlertsEnabled));
        var maint = new Forms.ToolStripMenuItem("Manutenção mensal (só avisa)", null, (_, _) => SetMaintenance(!_settings.MaintenanceEnabled));
        var boot = new Forms.ToolStripMenuItem("Iniciar com o Windows", null, async (_, _) => await ToggleAutoStartAsync());
        var update = new Forms.ToolStripMenuItem("Procurar atualização", null, async (_, _) =>
        {
            ShowFromTray(); // as perguntas e respostas aparecem na janela
            if (_update != null) await AskUpdateAsync(); else await CheckUpdateAsync(manual: true);
        });
        menu.Items.AddRange(new Forms.ToolStripItem[] { open, new Forms.ToolStripSeparator(), gm, alerts, maint, boot, update, new Forms.ToolStripSeparator() });
        menu.Items.Add("Sair", null, (_, _) => ExitApp());
        menu.Opening += (_, _) => { gm.Checked = _settings.AutoGameMode; alerts.Checked = _settings.AlertsEnabled; maint.Checked = _settings.MaintenanceEnabled; boot.Checked = AutoStart.IsEnabled(); };

        using (var s = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico")).Stream)
            _tray = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(s, Forms.SystemInformation.SmallIconSize), Text = "Melhora Aí", ContextMenuStrip = menu, Visible = true };
        _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) ShowFromTray(); };

        Closing += (_, e) =>
        {
            if (_exiting) return;
            e.Cancel = true;
            HideToTray();
        };
        // Desligar ou sair da conta do Windows: fecha de verdade (senão o Closing cancelado seguraria o desligamento)
        Application.Current.SessionEnding += (_, _) => _exiting = true;

        // Tarefa criada por versão antiga (apontando para o .exe fora de Arquivos de Programas): passa para a cópia protegida
        string? exe = Environment.ProcessPath;
        if (exe != null) _ = Task.Run(() => { try { AutoStart.MigrateIfNeeded(exe, WindowsIdentity.GetCurrent().Name); } catch { } });
    }

    /// <summary>Aberto pelo Windows (--tray): cria a janela sem mostrar. Sensores e hardware só carregam quando ela for aberta.</summary>
    public void StartInTray()
    {
        new WindowInteropHelper(this).EnsureHandle();
        // depois que o Modo jogo montou a lista de jogos, devolve a memória da inicialização
        _ = Dispatcher.InvokeAsync(async () => { await Task.Delay(15000); if (!IsVisible) TrimMemory(); });
    }

    private async Task EnsureHardwareLoadedAsync()
    {
        if (_hwLoaded) return;
        _hwLoaded = true;
        await LoadHardwareAsync();
    }

    private void ShowFromTray()
    {
        if (_framesPaused) { _frames.Start(); _framesPaused = false; }
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        if (PageDash.IsVisible) _ = ShowTempHistoryAsync(); // inclui o que foi gravado com a janela escondida
    }

    private void HideToTray()
    {
        Hide();
        if (!NeedsLive) { _frames.Dispose(); _framesPaused = true; } // ninguém precisa do FPS: desliga a captura até a janela voltar
        if (!_settings.TrayHintShown)
        {
            _settings.TrayHintShown = true;
            try { _settings.Save(); } catch { }
            _toast ??= new ToastWindow();
            _toast.Notify("O Melhora Aí continua aqui perto do relógio",
                "Escondido ele fica leve e o Modo jogo segue funcionando. Para sair de vez: botão direito no ícone → Sair.", "");
        }
        TrimMemory();
    }

    /// <summary>Devolve ao Windows a memória que a janela usava; ela volta sozinha quando a janela for aberta.</summary>
    private static void TrimMemory()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        using var me = Process.GetCurrentProcess();
        EmptyWorkingSet(me.Handle);
    }

    /// <summary>Overlay ligado (inclusive pelo atalho com a janela escondida): precisa de hardware carregado e da captura de FPS.</summary>
    private void WakeForOverlay()
    {
        if (_framesPaused) { _frames.Start(); _framesPaused = false; }
        _ = EnsureHardwareLoadedAsync();
    }

    private async Task ToggleAutoStartAsync()
    {
        string? exe = Environment.ProcessPath;
        if (exe == null) return;
        bool on = AutoStart.IsEnabled();
        string user = WindowsIdentity.GetCurrent().Name;
        string? err;
        try { err = await Task.Run(() => on ? AutoStart.Disable() : AutoStart.EnableSecure(exe, user)); }
        catch (Exception ex) { err = ex.Message; }
        _toast ??= new ToastWindow();
        if (err != null) _toast.Notify("Iniciar com o Windows", "Não deu certo: " + err, "");
        else _toast.Notify("Iniciar com o Windows", on ? "Desligado." : "Ligado: o Melhora Aí abre escondido perto do relógio 30 s depois de você entrar no Windows " +
                           $"(uma cópia protegida fica em {AutoStart.SecureDir}).", "");
    }

    private void ExitApp()
    {
        _exiting = true;
        Close();
    }
}
