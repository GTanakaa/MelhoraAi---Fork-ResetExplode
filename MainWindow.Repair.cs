using System.Windows;

namespace ResetExplode;

// "Reparar o Windows" (página Quedas e reinícios)
public partial class MainWindow
{
    private bool _repairing;

    private void ShowRepairTip(int blueScreens)
    {
        if (_repairing) return;
        var lines = new List<string>();
        if (blueScreens > 0) lines.Add($"Houve {blueScreens} tela(s) azul(is) nos últimos 30 dias: vale rodar o reparo.");
        if (_settings.LastRepair is { Length: > 0 } last) lines.Add("Última vez: " + last);
        RepairTip.Text = string.Join("\n", lines);
        RepairTip.Visibility = lines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // Atalho do Checkup e do Otimizar: abre o card de reparo
    private void OpenRepair_Click(object sender, RoutedEventArgs e)
    {
        NavCrash.IsChecked = true;
        Dispatcher.BeginInvoke(() => RepairCard.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private async void BtnWinSxS_Click(object sender, RoutedEventArgs e)
    {
        if (_repairing) return;
        if (MessageBox.Show("Limpar os componentes antigos do Windows (pasta WinSxS)?\n\n" +
                            "Apaga as versões antigas de partes do Windows que já foram substituídas por atualizações. É o mesmo que o Windows faz sozinho " +
                            "depois de 30 dias. Leva de alguns minutos a meia hora.\n\n" +
                            "Atenção: depois dela, pode não dar mais para desinstalar atualizações do Windows já instaladas.",
                            "Limpar componentes", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        _repairing = true;
        BtnRepair.IsEnabled = BtnWinSxS.IsEnabled = false;
        RepairTip.Visibility = Visibility.Collapsed;
        RepairResult.Text = "";
        RepairProgressPanel.Visibility = Visibility.Visible;
        void Show(double pct) => Dispatcher.BeginInvoke(() =>
        {
            RepairStatus.Text = "DISM: limpando os componentes antigos…";
            RepairPct.Text = $"{pct:0}%";
            RepairBar.ScaleX = pct / 100;
        });
        try
        {
            var drive = new System.IO.DriveInfo(System.IO.Path.GetPathRoot(Environment.SystemDirectory)!);
            long before = drive.AvailableFreeSpace;
            Show(0);
            var (code, msg) = await Task.Run(() => WindowsRepair.CleanupAsync(Show));
            drive = new System.IO.DriveInfo(drive.Name);
            if (code == 0)
            {
                msg += " " + WindowsRepair.Freed(before, drive.AvailableFreeSpace);
                LogChange("componentes antigos do Windows limpos (WinSxS)");
            }
            RepairResult.Text = "Limpar componentes: " + msg;
        }
        catch (Exception ex) { RepairResult.Text = "Não foi possível limpar: " + ex.Message; }
        finally
        {
            _repairing = false;
            BtnRepair.IsEnabled = BtnWinSxS.IsEnabled = true;
            RepairProgressPanel.Visibility = Visibility.Collapsed;
        }
    }

    private async void BtnRepair_Click(object sender, RoutedEventArgs e)
    {
        if (_repairing) return;
        var ok = MessageBox.Show("Verificar e reparar os arquivos do Windows?\n\n" +
                                 "1. DISM: confere a cópia de reparo do Windows e baixa do Windows Update o que estiver faltando (usa internet).\n" +
                                 "2. SFC: confere os arquivos do sistema e conserta os corrompidos.\n\n" +
                                 "Leva de 10 a 30 minutos. Dá para usar o PC, mas deixe o app aberto até terminar.",
                                 "Reparar o Windows", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (ok != MessageBoxResult.Yes) return;

        _repairing = true;
        BtnRepair.IsEnabled = BtnWinSxS.IsEnabled = false;
        RepairTip.Visibility = Visibility.Collapsed;
        RepairResult.Text = "";
        RepairProgressPanel.Visibility = Visibility.Visible;
        void Show(string step, double pct) => Dispatcher.BeginInvoke(() =>
        {
            RepairStatus.Text = step;
            RepairPct.Text = $"{pct:0}%";
            RepairBar.ScaleX = pct / 100;
        });
        try
        {
            Show("1 de 2 · DISM: conferindo a cópia de reparo do Windows…", 0);
            var dism = await Task.Run(() => WindowsRepair.DismAsync(p => Show("1 de 2 · DISM: conferindo a cópia de reparo do Windows…", p)));
            Show("2 de 2 · SFC: conferindo os arquivos do sistema…", 0);
            var sfc = await Task.Run(() => WindowsRepair.SfcAsync(p => Show("2 de 2 · SFC: conferindo os arquivos do sistema…", p)));

            RepairResult.Text = $"DISM: {dism.Message}\nSFC: {sfc.Message}";
            _settings.LastRepair = $"{DateTime.Now:dd/MM/yyyy} · {sfc.Message}";
            if (sfc.Outcome == RepairOutcome.Repaired) LogChange("arquivos do Windows consertados (SFC)");
            else try { _settings.Save(); } catch { }

            if (sfc.Outcome is RepairOutcome.Repaired or RepairOutcome.Pending &&
                MessageBox.Show(sfc.Message + "\n\nReiniciar agora? Salve o que estiver aberto antes.", "Reparar o Windows",
                                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("shutdown.exe", "/r /t 5") { CreateNoWindow = true, UseShellExecute = false });
        }
        catch (Exception ex) { RepairResult.Text = "Não foi possível rodar o reparo: " + ex.Message; }
        finally
        {
            _repairing = false;
            BtnRepair.IsEnabled = BtnWinSxS.IsEnabled = true;
            RepairProgressPanel.Visibility = Visibility.Collapsed;
        }
    }
}
