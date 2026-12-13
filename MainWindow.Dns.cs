using System.Windows;

namespace ResetExplode;

// "DNS mais rápido" (página Rede)
public partial class MainWindow
{
    private bool _dnsBusy;

    private void ShowDnsRestore() =>
        BtnDnsRestore.Visibility = _settings.DnsBackup != null ? Visibility.Visible : Visibility.Collapsed;

    private async Task MeasureDnsAsync()
    {
        if (_dnsBusy) return;
        var nic = NetworkTest.ActiveAdapter();
        if (nic == null) { DnsSummary.Text = "Nenhuma conexão ativa com roteador."; return; }
        _dnsBusy = true;
        BtnDns.IsEnabled = false;
        DnsSummary.Text = "Medindo…";
        try
        {
            var r = await DnsSpeed.MeasureAsync(nic, CancellationToken.None);
            DnsList.ItemsSource = r;
            DnsSummary.Text = DnsSpeed.Summary(r, DnsSpeed.Recommend(r));
        }
        catch (Exception ex) { DnsSummary.Text = "Não foi possível medir: " + ex.Message; }
        finally { _dnsBusy = false; BtnDns.IsEnabled = true; ShowDnsRestore(); }
    }

    private async void BtnDns_Click(object sender, RoutedEventArgs e)
    {
        DnsResultText.Text = "";
        await MeasureDnsAsync();
    }

    private async void DnsUse_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: DnsResult { Provider: DnsProvider p } } || _dnsBusy) return;
        var nic = NetworkTest.ActiveAdapter();
        if (nic == null) return;
        if (MessageBox.Show($"Usar o DNS {p.Name} ({string.Join(", ", p.V4)}) na conexão \"{nic.Name}\"?\n\n" +
                            "O DNS de agora fica guardado: dá para voltar com VOLTAR AO DNS ORIGINAL.",
                            "DNS mais rápido", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            // guarda o original só na primeira troca (trocar de novo não perde o que era antes do app)
            if (_settings.DnsBackup == null || _settings.DnsBackup.AdapterId != nic.Id) _settings.DnsBackup = DnsSpeed.ReadConfig(nic);
            try { _settings.Save(); } catch { }
            await Task.Run(() => DnsSpeed.Apply(nic, p));
            LogChange($"DNS trocado para {p.Name}");
            DnsResultText.Text = $"Pronto: a conexão \"{nic.Name}\" agora usa o DNS {p.Name}.";
        }
        catch (Exception ex) { DnsResultText.Text = "Não foi possível trocar o DNS: " + ex.Message; }
        await MeasureDnsAsync();
    }

    private async void BtnDnsRestore_Click(object sender, RoutedEventArgs e)
    {
        var b = _settings.DnsBackup;
        if (b == null || _dnsBusy) return;
        var nic = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.Id == b.AdapterId);
        if (nic == null) { DnsResultText.Text = "A conexão em que o DNS foi trocado não está ligada agora. Ligue-a e tente de novo."; return; }
        try
        {
            await Task.Run(() => DnsSpeed.Restore(nic, b));
            _settings.DnsBackup = null;
            LogChange("DNS voltou ao original");
            DnsResultText.Text = b.V4 == null ? "Pronto: o DNS voltou a ser o automático (do roteador)." : $"Pronto: o DNS voltou a ser {string.Join(", ", b.V4)}.";
        }
        catch (Exception ex) { DnsResultText.Text = "Não foi possível voltar o DNS: " + ex.Message; }
        await MeasureDnsAsync();
    }
}
