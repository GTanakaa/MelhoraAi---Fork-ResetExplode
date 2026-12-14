using System.Windows;

namespace ResetExplode;

// "Windows Update enviando para outros PCs" (página Rede)
public partial class MainWindow
{
    private bool _doBusy;

    private async Task RefreshDeliveryAsync()
    {
        if (_doBusy) return;
        _doBusy = true;
        try
        {
            var s = await DeliveryOpt.ReadAsync();
            if (s == null)
            {
                DoText.Text = "Não foi possível ler a Otimização de Entrega neste Windows.";
                BtnDoLan.Visibility = BtnDoUndo.Visibility = Visibility.Collapsed;
                return;
            }
            var (offer, text) = DeliveryOpt.Assess(s);
            DoText.Text = text;
            BtnDoLan.Visibility = offer ? Visibility.Visible : Visibility.Collapsed;
            bool canUndo = _settings.DoBackup != null && _settings.DoBackup != s.Mode && s.Provider.Equals("DefaultProvider", StringComparison.OrdinalIgnoreCase);
            BtnDoUndo.Content = canUndo ? $"DESFAZER (VOLTAR PARA {DeliveryOpt.Name(_settings.DoBackup!).ToUpperInvariant()})" : "DESFAZER";
            BtnDoUndo.Visibility = canUndo ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception ex) { DoText.Text = $"Não foi possível ler: {ex.Message}"; }
        finally { _doBusy = false; }
    }

    private async void BtnDoLan_Click(object sender, RoutedEventArgs e)
    {
        if (_doBusy) return;
        var s = await DeliveryOpt.ReadAsync();
        if (s == null || s.Mode != "Internet") { await RefreshDeliveryAsync(); return; }
        if (!await RestoreGuardAsync()) return;
        _doBusy = true;
        DoText.Text = "Aplicando…";
        string? err = await DeliveryOpt.SetAsync("Lan");
        _doBusy = false;
        if (err != null) { MessageBox.Show(this, $"Não foi possível trocar: {err}", "Otimização de Entrega", MessageBoxButton.OK, MessageBoxImage.Warning); }
        else
        {
            _settings.DoBackup ??= s.Mode;
            _settings.Save();
            LogChange("Otimização de Entrega: só rede local");
        }
        await RefreshDeliveryAsync();
    }

    private async void BtnDoUndo_Click(object sender, RoutedEventArgs e)
    {
        if (_doBusy || _settings.DoBackup is not string prev) return;
        _doBusy = true;
        DoText.Text = "Desfazendo…";
        string? err = await DeliveryOpt.SetAsync(prev);
        _doBusy = false;
        if (err != null) { MessageBox.Show(this, $"Não foi possível desfazer: {err}", "Otimização de Entrega", MessageBoxButton.OK, MessageBoxImage.Warning); }
        else
        {
            _settings.DoBackup = null;
            _settings.Save();
            LogChange($"Otimização de Entrega: de volta para {DeliveryOpt.Name(prev)}");
        }
        await RefreshDeliveryAsync();
    }
}
