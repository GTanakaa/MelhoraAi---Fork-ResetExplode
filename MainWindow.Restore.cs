using System.Diagnostics;
using System.Windows;

namespace ResetExplode;

/// <summary>Ponto de restauração: botão para criar na hora e opção (desligada por padrão) de criar antes de aplicar ajustes.</summary>
public partial class MainWindow
{
    private bool _restoreBusy;

    private async Task RefreshRestoreInfoAsync()
    {
        RestoreChk.IsChecked = _settings.RestoreBeforeTweaks;
        var latest = await Task.Run(RestorePoint.Latest);
        RestoreInfo.Text = latest is DateTime l
            ? $"Último ponto de restauração: {l:dd/MM/yyyy HH:mm} ({RestorePoint.Ago(l, DateTime.Now)})."
            : "Nenhum ponto de restauração encontrado.";
    }

    private void RestoreChk_Click(object sender, RoutedEventArgs e)
    {
        _settings.RestoreBeforeTweaks = RestoreChk.IsChecked == true;
        try { _settings.Save(); } catch { }
    }

    private async Task<RestoreResult?> CreateRestorePointAsync()
    {
        if (_restoreBusy) return null;
        _restoreBusy = true;
        BtnRestorePoint.IsEnabled = false;
        OptTweaks.IsEnabled = false;
        RestoreInfo.Text = "Criando ponto de restauração… (pode levar até 1 minuto)";
        System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait; // também aparece quando vem do Checkup
        try { return await Task.Run(() => RestorePoint.Create("MELHORA AÍ - antes dos ajustes")); }
        finally
        {
            System.Windows.Input.Mouse.OverrideCursor = null;
            _restoreBusy = false;
            BtnRestorePoint.IsEnabled = true;
            OptTweaks.IsEnabled = true;
        }
    }

    private async void BtnRestorePoint_Click(object sender, RoutedEventArgs e)
    {
        var r = await CreateRestorePointAsync();
        if (r == null) return;
        await RefreshRestoreInfoAsync();
        if (r.Outcome == RestoreOutcome.ProtectionOff) OfferProtectionSettings(r.Message);
        else MessageBox.Show(this, r.Message, "Ponto de restauração", MessageBoxButton.OK,
                             r.Outcome == RestoreOutcome.Failed ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }

    private void OfferProtectionSettings(string message)
    {
        if (MessageBox.Show(this, message + "\n\nAbrir a Proteção do Sistema agora?", "Ponto de restauração",
                            MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            try { Process.Start(new ProcessStartInfo("SystemPropertiesProtection.exe") { UseShellExecute = true }); } catch { }
    }

    /// <summary>Antes de mudar algo no Windows: cria o ponto se o usuário ligou a opção. false = não aplicar.</summary>
    private async Task<bool> RestoreGuardAsync()
    {
        if (!_settings.RestoreBeforeTweaks) return true;
        var r = await CreateRestorePointAsync();
        if (r == null) return false; // já está criando um: espere terminar
        await RefreshRestoreInfoAsync();
        if (r.Outcome is RestoreOutcome.Created or RestoreOutcome.RecentExists) return true;
        return MessageBox.Show(this, r.Message + "\n\nAplicar o ajuste mesmo assim, sem ponto de restauração?", "Ponto de restauração",
                               MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    }
}
