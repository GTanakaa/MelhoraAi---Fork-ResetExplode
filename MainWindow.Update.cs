using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace ResetExplode;

/// <summary>Aviso de versão nova: confere o GitHub 2 min depois de abrir e depois a cada 24 h. Não baixa nada sozinho.</summary>
public partial class MainWindow
{
    private UpdateInfo? _update;
    private DispatcherTimer? _updateTimer;

    private void InitUpdates()
    {
        SideVersion.Text = $"v{UpdateChecker.Version}";
        if (!_settings.CheckUpdates) return;
        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Interval = TimeSpan.FromHours(24);
            await CheckUpdateAsync();
        };
        _updateTimer.Start();
    }

    private async Task CheckUpdateAsync()
    {
        UpdateInfo? u;
        try { u = await UpdateChecker.CheckAsync(UpdateChecker.BuildSha); }
        catch { return; } // sem internet ou GitHub fora do ar: tenta de novo amanhã
        if (u == null) return;

        _update = u;
        SideVersion.Text = $"v{UpdateChecker.Version} · versão nova disponível";
        SideVersion.Foreground = Fg;
        SideVersion.TextDecorations = TextDecorations.Underline;
        SideVersion.Cursor = Cursors.Hand;
        SideVersion.ToolTip = "Abrir a página de download do Melhora Aí";

        if (_settings.UpdateNotifiedSha == u.Sha) return; // já avisou desta versão
        _settings.UpdateNotifiedSha = u.Sha;
        try { _settings.Save(); } catch { }
        AddEvent("", "Versão nova do Melhora Aí", "Clique na versão, no canto do menu, para baixar.", "");
        _alertNav = u.Url;
        _tray?.ShowBalloonTip(15000, "Versão nova do Melhora Aí", "Clique aqui para abrir a página de download.", System.Windows.Forms.ToolTipIcon.Info);
    }

    private void SideVersion_Click(object sender, MouseButtonEventArgs e)
    {
        if (_update != null) OpenInBrowser(_update.Url);
    }

    /// <summary>Abre pelo Explorer, para o navegador não herdar o modo administrador do app.</summary>
    private static void OpenInBrowser(string url)
    {
        try { Process.Start("explorer.exe", $"\"{url}\""); } catch { }
    }
}
