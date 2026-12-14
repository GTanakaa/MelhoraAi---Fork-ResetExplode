using System.Windows;
using System.Windows.Controls;

namespace ResetExplode;

/// <summary>Aba MELHORA FERRAMENTAS · Inicialização: programas que abrem junto com o Windows.</summary>
public partial class MainWindow
{
    private void ScanStartup()
    {
        List<StartupEntry> list;
        try { list = StartupManager.List(); }
        catch (Exception ex) { StartupResult.Text = $"Não foi possível listar: {ex.Message}"; return; }

        StartupList.ItemsSource = list;
        _ = ShowBootPerfAsync(list);
        _ = RefreshServicesAsync();
        int on = list.Count(e => e.Enabled);
        StartupSummary.Text = list.Count == 0 ? "NENHUM PROGRAMA NA INICIALIZAÇÃO"
                            : $"{list.Count} PROGRAMAS · {on} ATIVADOS · {list.Count - on} DESATIVADOS";
        BtnStartupRestore.IsEnabled = _settings.StartupRemoved.Count > 0;
        BtnStartupRestore.Content = _settings.StartupRemoved.Count > 0
            ? $"RESTAURAR REMOVIDOS ({_settings.StartupRemoved.Count})" : "RESTAURAR REMOVIDOS";
    }

    /// <summary>Tempo de inicialização e o que atrasou, do registro do Windows; marca na lista os programas que atrasaram.</summary>
    private async Task ShowBootPerfAsync(List<StartupEntry> list)
    {
        BootSummary.ItemsSource = new[] { "Lendo o registro de inicialização do Windows…" };
        try
        {
            var events = await Task.Run(() => BootPerf.ReadEvents(60));
            var slow = BootPerf.Slow(events);
            BootSummary.ItemsSource = BootPerf.Summary(BootPerf.Boots(events));
            BootSlow.ItemsSource = slow.Take(10).ToList();
            BootSlowTitle.Visibility = slow.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            BootSlowNone.Visibility = slow.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var e in list)
                e.Delay = BootPerf.Match(e.Command, slow) is { } s ? $"Atrasou a inicialização: {s.Text}" : "";
            StartupList.ItemsSource = null;
            StartupList.ItemsSource = list;
        }
        catch (Exception ex) { BootSummary.ItemsSource = new[] { "Não foi possível ler o registro de inicialização do Windows: " + ex.Message }; }
    }

    private void BtnStartupScan_Click(object sender, RoutedEventArgs e)
    {
        StartupResult.Text = "";
        ScanStartup();
    }

    private void StartupToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { Tag: StartupEntry item } box) return;
        bool turnOn = box.IsChecked == true;
        if (item.Machine && !RequireAdmin()) { box.IsChecked = item.Enabled; return; }
        try
        {
            StartupManager.SetEnabled(item, turnOn);
            StartupResult.Text = $"{item.Name}: {(turnOn ? "ativado" : "desativado")}. Vale na próxima inicialização do Windows.";
        }
        catch (Exception ex) { StartupResult.Text = $"{item.Name}: falhou ({ex.Message})."; }
        ScanStartup();
    }

    private void StartupRemove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: StartupEntry item }) return;
        if (item.Machine && !RequireAdmin()) return;
        var r = MessageBox.Show($"Remover \"{item.Name}\" da inicialização do Windows?\n\n{item.Command}\n\n" +
                                "O programa continua instalado, só deixa de abrir sozinho. " +
                                "Dá para desfazer em \"Restaurar removidos\".\n\n" +
                                "Se só quiser testar, prefira desligar o interruptor.",
                                "Inicialização", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        try
        {
            _settings.StartupRemoved.Add(StartupManager.Remove(item));
            _settings.Save();
            StartupResult.Text = $"{item.Name} removido da inicialização.";
        }
        catch (Exception ex) { StartupResult.Text = $"{item.Name}: não foi possível remover ({ex.Message})."; }
        ScanStartup();
    }

    private void BtnStartupRestore_Click(object sender, RoutedEventArgs e)
    {
        var removed = _settings.StartupRemoved;
        if (removed.Count == 0) return;
        if (removed.Any(b => b.Machine) && !RequireAdmin()) return;
        string names = string.Join("\n", removed.Take(12).Select(b => $"  • {b.Name}"))
                       + (removed.Count > 12 ? $"\n  … e mais {removed.Count - 12}" : "");
        var r = MessageBox.Show($"Devolver {removed.Count} programas à inicialização do Windows?\n\n{names}",
                                "Inicialização", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;

        var failed = new List<string>();
        foreach (var b in removed.ToList())
        {
            try { StartupManager.Restore(b); removed.Remove(b); }
            catch (Exception ex) { failed.Add($"{b.Name} ({ex.Message})"); }
        }
        _settings.Save();
        StartupResult.Text = failed.Count == 0 ? "Programas restaurados." : $"Não restaurados: {string.Join("; ", failed)}";
        ScanStartup();
    }

    // ================= Atualizadores em segundo plano =================

    private bool _svcBusy;

    private async Task RefreshServicesAsync()
    {
        try
        {
            var all = await Task.Run(BackgroundServices.Read);
            // Serviço que sumiu (o programa trocou de versão ou foi removido): não há o que desfazer.
            foreach (var k in _settings.ServiceBackup.Keys.Where(k => !all.Any(s => s.Name.Equals(k, StringComparison.OrdinalIgnoreCase))).ToList())
                _settings.ServiceBackup.Remove(k);
            var rows = BackgroundServices.Build(all.Select(s => (s.Name, s.StartMode)), _settings.ServiceBackup);
            SvcList.ItemsSource = rows;
            int auto = rows.Count(r => r.IsAuto);
            SvcStatus.Text = rows.Count == 0 ? "Nenhum atualizador desta lista inicia com o Windows neste PC."
                           : auto == 0 ? "Todos os atualizadores da lista já estão em Manual."
                           : $"{auto} atualizador(es) iniciam com o Windows.";
        }
        catch (Exception ex) { SvcStatus.Text = $"Não foi possível ler os serviços: {ex.Message}"; }
    }

    private async void Svc_Click(object sender, RoutedEventArgs e)
    {
        if (_svcBusy || sender is not FrameworkElement { Tag: ServiceRow r }) return;
        _svcBusy = true;
        try
        {
            if (r.IsAuto)
            {
                if (MessageBox.Show(this, $"{r.Name}: passar para Manual?\n\nO serviço deixa de iniciar com o Windows e só roda quando o programa precisa. " +
                                          "O programa continua se atualizando pela tarefa agendada dele. Vale a partir do próximo reinício.\n\n" +
                                          "Para voltar: DESFAZER, nesta mesma lista.",
                                    "Atualizadores em segundo plano", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
                if (!await RestoreGuardAsync()) return;
                bool delayed = (await Task.Run(BackgroundServices.Read)).Any(s => s.Name.Equals(r.Service, StringComparison.OrdinalIgnoreCase) && s.Delayed);
                r.Status = "Aplicando…";
                string? err = await BackgroundServices.SetManualAsync(r.Service);
                if (err != null) { r.Status = $"Não foi possível: {err}."; return; }
                _settings.ServiceBackup[r.Service] = delayed ? "delayed-auto" : "auto";
                _settings.Save();
                LogChange($"serviço {r.Name}: Manual");
            }
            else if (_settings.ServiceBackup.FirstOrDefault(k => k.Key.Equals(r.Service, StringComparison.OrdinalIgnoreCase)) is { Key: not null } b)
            {
                r.Status = "Desfazendo…";
                string? err = await BackgroundServices.RestoreAsync(r.Service, b.Value);
                if (err != null && !err.StartsWith("o serviço não existe")) { r.Status = $"Não foi possível: {err}."; return; }
                _settings.ServiceBackup.Remove(b.Key);
                _settings.Save();
                LogChange($"serviço {r.Name}: de volta ao automático");
            }
            await RefreshServicesAsync();
        }
        finally { _svcBusy = false; }
    }
}
