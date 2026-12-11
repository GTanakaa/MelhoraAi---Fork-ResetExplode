using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace ResetExplode;

/// <summary>Aviso de versão nova: confere o GitHub 2 min depois de abrir e depois a cada 24 h. Não baixa nada sozinho.</summary>
public partial class MainWindow
{
    private UpdateInfo? _update;
    private DispatcherTimer? _updateTimer;
    private bool _updating, _checkingUpdate;

    private void InitUpdates()
    {
        SideVersion.Text = $"v{UpdateChecker.Version}";
        SideVersion.Cursor = Cursors.Hand;
        SideVersion.ToolTip = "Clique para procurar atualização";
        // depois de uma atualização: apaga a versão antiga (ela pode levar uns segundos para soltar o arquivo)
        if (Environment.ProcessPath is string me) _ = Task.Run(() => UpdateInstaller.CleanUp(me));
        if (!_settings.CheckUpdates) return;
        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Interval = TimeSpan.FromHours(24);
            await CheckUpdateAsync();
        };
        _updateTimer.Start();
    }

    /// <summary>manual = pedido pelo usuário (rodapé ou ícone): sempre responde, mesmo quando não há versão nova.</summary>
    private async Task CheckUpdateAsync(bool manual = false)
    {
        if (_checkingUpdate || _updating) return;
        _checkingUpdate = true;
        string before = SideVersion.Text;
        if (manual) SideVersion.Text = "Procurando atualização…";
        UpdateInfo? u;
        try { u = await UpdateChecker.CheckAsync(UpdateChecker.BuildSha); }
        catch
        {
            // sem internet ou GitHub fora do ar: no automático, tenta de novo amanhã
            if (manual) UpdateMessage("Não foi possível falar com o GitHub agora. Confira a internet e tente de novo.");
            return;
        }
        finally
        {
            _checkingUpdate = false;
            if (manual) SideVersion.Text = before;
        }
        if (u == null)
        {
            if (manual) UpdateMessage(UpdateChecker.BuildSha == null
                ? "Esta cópia foi gerada fora da página de download e não recebe atualizações automáticas."
                : $"Você já está na versão mais recente (v{UpdateChecker.Version}).");
            return;
        }

        _update = u;
        SideVersion.Text = $"v{UpdateChecker.Version} · versão nova disponível";
        SideVersion.Foreground = Fg;
        SideVersion.TextDecorations = TextDecorations.Underline;
        SideVersion.Cursor = Cursors.Hand;
        SideVersion.ToolTip = "Clique para atualizar";

        if (manual) { await AskUpdateAsync(); return; }
        if (_settings.UpdateNotifiedSha == u.Sha) return; // já avisou desta versão
        _settings.UpdateNotifiedSha = u.Sha;
        try { _settings.Save(); } catch { }
        AddEvent("", "Versão nova do Melhora Aí", "Clique na versão, no canto do menu, para atualizar.", "");
        _alertNav = UpdateNav;
        _tray?.ShowBalloonTip(15000, "Versão nova do Melhora Aí", "Clique aqui para atualizar (o app baixa, confere e reabre sozinho).", System.Windows.Forms.ToolTipIcon.Info);
    }

    private const string UpdateNav = "update";

    private async void SideVersion_Click(object sender, MouseButtonEventArgs e)
    {
        if (_update != null) await AskUpdateAsync();
        else await CheckUpdateAsync(manual: true);
    }

    private void UpdateMessage(string text) =>
        MessageBox.Show(this, text, "MELHORA AÍ · Atualização", MessageBoxButton.OK, MessageBoxImage.Information);

    private async Task AskUpdateAsync()
    {
        if (_update == null || _updating) return;
        var r = MessageBox.Show(this,
            "Há uma versão nova do Melhora Aí.\n\nAtualizar agora? O app baixa a versão nova (cerca de 190 MB), confere se o arquivo é o " +
            "publicado no GitHub e reabre sozinho. Testes e benchmarks em andamento serão interrompidos.\n\n" +
            "Não = abrir a página de download no navegador.",
            "MELHORA AÍ · Atualização", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Yes);
        if (r == MessageBoxResult.Yes) await InstallUpdateAsync();
        else if (r == MessageBoxResult.No) OpenInBrowser(_update.Url);
    }

    private async Task InstallUpdateAsync()
    {
        string? exe = Environment.ProcessPath;
        // rodando pelo "dotnet" (desenvolvimento) não há .exe próprio para trocar
        if (exe == null || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            || Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            OpenInBrowser(_update!.Url);
            return;
        }
        _updating = true;
        int shown = -1;
        try
        {
            string file = await UpdateInstaller.DownloadAsync(exe, p =>
            {
                int pct = (int)(p * 100);
                if (pct == shown) return;
                shown = pct;
                Dispatcher.BeginInvoke(() => { if (_updating) SideVersion.Text = $"Baixando a versão nova… {pct}%"; });
            }, CancellationToken.None);
            SideVersion.Text = "Instalando a versão nova…";
            UpdateInstaller.Swap(exe, file);
            try { UpdateInstaller.StartNew(exe); }
            catch { UpdateInstaller.Revert(exe); throw; }
            ExitApp();
        }
        catch (Exception ex)
        {
            _updating = false;
            try { File.Delete(UpdateInstaller.NewPath(exe)); } catch { }
            SideVersion.Text = $"v{UpdateChecker.Version} · versão nova disponível";
            MessageBox.Show(this, "Não foi possível atualizar: " + ex.Message + "\n\nO Melhora Aí continua na versão atual. Você pode baixar pela página de download.",
                "MELHORA AÍ · Atualização", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Abre pelo Explorer, para o navegador não herdar o modo administrador do app.</summary>
    private static void OpenInBrowser(string url)
    {
        try { Process.Start("explorer.exe", $"\"{url}\""); } catch { }
    }
}
