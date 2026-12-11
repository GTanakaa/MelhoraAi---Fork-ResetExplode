using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace ResetExplode;

/// <summary>Modo jogo automático (aba MELHORA JOGOS): vigia os jogos com perfil e aplica o perfil quando um deles abre.</summary>
public partial class MainWindow
{
    private List<GameModeTarget> _gmTargets = new();
    private readonly ConcurrentDictionary<string, string?> _gmGuess = new();
    private DispatcherTimer? _gmTimer;
    private (GameModeTarget Target, Process Proc, string Applied)? _gm;
    private string? _gmOldPlan;
    private bool _gmBusy;

    private void InitGameMode()
    {
        // O app fechou (ou caiu) no meio de um jogo: devolve o plano de energia de antes
        if (_settings.GameModePrevPlan is string old)
        {
            try { GameLauncher.RestorePlan(old); } catch { }
            _settings.GameModePrevPlan = null;
            try { _settings.Save(); } catch { }
        }
        GmChk.IsChecked = _settings.AutoGameMode;
        _gmTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _gmTimer.Tick += async (_, _) => await GameModeTickAsync();
        UpdateGameModeStatus();
        if (_settings.AutoGameMode) _ = StartGameModeAsync();
    }

    private async void GmChk_Click(object sender, RoutedEventArgs e) => await SetAutoGameModeAsync(GmChk.IsChecked == true);

    private async Task SetAutoGameModeAsync(bool on)
    {
        _settings.AutoGameMode = on;
        try { _settings.Save(); } catch { }
        if (_settings.AutoGameMode) await StartGameModeAsync();
        else
        {
            _gmTimer?.Stop();
            if (_gm != null) EndGameMode("Modo jogo desligado");
            UpdateGameModeStatus();
        }
    }

    private async Task StartGameModeAsync()
    {
        GmStatus.Text = "Procurando os jogos com perfil…";
        await RefreshGameModeTargetsAsync();
        if (_settings.AutoGameMode) _gmTimer?.Start();
    }

    private async Task RefreshGameModeTargetsAsync()
    {
        try
        {
            if (_libGames.Count == 0)
            {
                var custom = _settings.CustomGames.ToList();
                var found = await Task.Run(() => GameLibrary.Scan(custom));
                if (_libGames.Count == 0) _libGames = found;
            }
            var games = _libGames.ToList();
            var profiles = new Dictionary<string, GameProfile>(_settings.GameProfiles);
            var known = new Dictionary<string, string?>(_exeGuess);
            _gmTargets = await Task.Run(() => GameModeWatcher.Targets(games, profiles,
                g => known.TryGetValue(g.Key, out var e) ? e : _gmGuess.GetOrAdd(g.Key, _ => GameLauncher.FindMainExe(g.InstallDir, g.Name))));
        }
        catch (Exception ex) { _gmTargets = new(); GmStatus.Text = "Falhou ao montar a lista de jogos: " + ex.Message; return; }
        UpdateGameModeStatus();
    }

    private void UpdateGameModeStatus()
    {
        if (GmStatus == null) return;
        if (!_settings.AutoGameMode)
            GmStatus.Text = "Desligado. Ligue para o perfil de cada jogo (prioridade e plano de energia) valer mesmo quando ele abre pela Steam ou por um atalho.";
        else if (_gm is { } cur)
            GmStatus.Text = $"Ativo em {cur.Target.Game}: {cur.Applied}. Tudo volta ao normal quando o jogo fechar.";
        else if (_gmTargets.Count == 0)
            GmStatus.Text = "Ligado, mas nenhum jogo tem perfil com prioridade ou Alto desempenho. Escolha um jogo e clique em PERFIL PARA MAIS FPS.";
        else
            GmStatus.Text = $"Vigiando {_gmTargets.Count} jogo(s): {string.Join(", ", _gmTargets.Select(t => t.Game).Take(4))}{(_gmTargets.Count > 4 ? "…" : "")}. " +
                            "Funciona com o Melhora Aí aberto ou escondido perto do relógio (ícone → Iniciar com o Windows, para valer sempre).";
    }

    private async Task GameModeTickAsync()
    {
        if (_gmBusy) return;
        _gmBusy = true;
        try
        {
            if (_gm is { } cur)
            {
                if (HasExited(cur.Proc)) EndGameMode($"{cur.Target.Game} fechou");
                return;
            }
            if (_launchCts != null || _gmTargets.Count == 0) return; // o JOGAR do app já aplica e desfaz o perfil
            var targets = _gmTargets;
            var hit = await Task.Run(() => FindRunningTarget(targets));
            if (hit is not { } h) return;
            if (!_settings.AutoGameMode) { h.Proc.Dispose(); return; }

            var p = h.Target.Profile;
            string? old = null;
            bool prioOk = await Task.Run(() =>
            {
                if (p.HighPerfPlan) { try { old = GameLauncher.EnterHighPerf(); } catch { } }
                if (p.Priority is not ("above" or "high")) return true;
                try { h.Proc.PriorityClass = GameLauncher.PriorityOf(p.Priority); return true; } catch { return false; }
            });
            _gmOldPlan = old;
            if (old != null) { _settings.GameModePrevPlan = old; try { _settings.Save(); } catch { } }
            string applied = GameModeWatcher.Describe(p, prioOk);
            _gm = (h.Target, h.Proc, applied);
            UpdateGameModeStatus();
            _toast ??= new ToastWindow();
            _toast.Notify($"Modo jogo · {h.Target.Game}", applied, "\uE7FC");
        }
        finally { _gmBusy = false; }
    }

    private static (GameModeTarget Target, Process Proc)? FindRunningTarget(List<GameModeTarget> targets)
    {
        var procs = Process.GetProcesses();
        try
        {
            var running = new List<(int, string)>();
            foreach (var pr in procs) { try { running.Add((pr.Id, pr.ProcessName)); } catch { } }
            var pick = GameModeWatcher.Pick(running, targets, pid =>
            {
                try { return procs.First(x => x.Id == pid).MainModule?.FileName; } catch { return null; }
            });
            if (pick is not { } pk) return null;
            try { return (pk.Target, Process.GetProcessById(pk.Pid)); } catch { return null; }
        }
        finally { foreach (var pr in procs) pr.Dispose(); }
    }

    private static bool HasExited(Process p)
    {
        try { return p.HasExited; }
        catch
        {
            // processo protegido (anticheat) pode negar a consulta: confere se o PID ainda existe
            try { using var again = Process.GetProcessById(p.Id); return false; } catch { return true; }
        }
    }

    private void EndGameMode(string why)
    {
        if (_gm is not { } cur) return;
        _gm = null;
        cur.Proc.Dispose();
        bool hadPlan = _gmOldPlan != null;
        if (_gmOldPlan is string old) _ = Task.Run(() => { try { GameLauncher.RestorePlan(old); } catch { } });
        _gmOldPlan = null;
        _settings.GameModePrevPlan = null;
        try { _settings.Save(); } catch { }
        UpdateGameModeStatus();
        _toast ??= new ToastWindow();
        _toast.Notify("Modo jogo", hadPlan ? $"{why}: plano de energia de volta ao normal." : $"{why}.", "\uE7FC");
    }

    /// <summary>Ao fechar o app no meio de um jogo: devolve o plano já (sem esperar), para não ficar preso no Alto desempenho.</summary>
    private void StopGameModeOnExit()
    {
        _gmTimer?.Stop();
        if (_gmOldPlan is string old)
        {
            try { GameLauncher.RestorePlan(old); _settings.GameModePrevPlan = null; _settings.Save(); } catch { }
        }
        _gm?.Proc.Dispose();
        _gm = null;
    }
}
