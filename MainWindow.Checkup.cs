using System.Diagnostics;
using System.Windows;

namespace ResetExplode;

/// <summary>Aba MELHORA FERRAMENTAS · Checkup, e o botão de solução usado também na aba Memória RAM.</summary>
public partial class MainWindow
{
    private async void RunCheckup()
    {
        BtnCheckupScan.IsEnabled = false;
        CheckupSummary.Text = "VERIFICANDO...";
        try
        {
            var list = await Task.Run(PerfCheckup.Run);
            CheckupList.ItemsSource = list;
            int warn = list.Count(x => x.Ok == false);
            CheckupSummary.Text = warn == 0 ? $"TUDO CERTO · {list.Count} ITENS" : $"{warn} PONTOS DE ATENÇÃO · {list.Count} ITENS";
        }
        catch (Exception ex) { CheckupSummary.Text = $"FALHA NA VERIFICAÇÃO · {ex.Message}"; }
        finally { BtnCheckupScan.IsEnabled = true; }
    }

    private void BtnCheckupScan_Click(object sender, RoutedEventArgs e) => RunCheckup();

    private async void Fix_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: CheckFinding { Fix: string fix } finding }) return;
        string arg = fix[(fix.IndexOf(':') + 1)..];
        try
        {
            switch (fix[..fix.IndexOf(':')])
            {
                case "tweak": await ApplyTweakFix(arg); break;
                case "nav": if (FindName(arg) is System.Windows.Controls.RadioButton nav) nav.IsChecked = true; break;
                case "uri": Process.Start(new ProcessStartInfo(arg) { UseShellExecute = true }); break;
                case "pagefile": await ApplyPageFileAuto(finding); break;
                case "bios":
                    MessageBox.Show(RamCheck.BiosGuide(arg, OcCheck.Motherboard().Maker), finding.Title, MessageBoxButton.OK, MessageBoxImage.Information);
                    break;
            }
        }
        catch (Exception ex) { MessageBox.Show($"Não foi possível: {ex.Message}", finding.Title, MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private async Task ApplyPageFileAuto(CheckFinding finding)
    {
        if (MessageBox.Show("A memória virtual volta ao padrão do Windows: \"Gerenciar automaticamente o tamanho do arquivo de paginação\". " +
                            "O Windows escolhe o tamanho e aumenta sozinho quando precisa.\n\nVale depois de reiniciar o PC. " +
                            "Para desfazer: Win+R → SystemPropertiesPerformance → Avançado → Memória virtual → Alterar.",
                            finding.Title, MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        if (!await RestoreGuardAsync()) return;
        RamCheck.SetPageFileAuto();
        LogChange("memória virtual no automático");
        MessageBox.Show("Aplicado. Reinicie o PC para valer.", finding.Title, MessageBoxButton.OK, MessageBoxImage.Information);
        ScanRam();
    }

    // Mesmo ajuste e mesmo backup da aba Otimização: "Restaurar originais" lá desfaz o que foi ligado aqui.
    private async Task ApplyTweakFix(string id)
    {
        var t = _tweaks.FirstOrDefault(x => x.Id == id);
        if (t == null) return;
        var r = MessageBox.Show($"{t.Description}\n\n{t.Effect}\n\nDá para desfazer em MELHORA FERRAMENTAS · Otimização · Restaurar originais." +
                                (t.NeedsRestart ? "\n\nVale depois de reiniciar o PC." : ""),
                                $"Ativar: {t.Title}", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (r != MessageBoxResult.OK) return;
        if (!await RestoreGuardAsync()) return;
        t.Write(true, _settings);
        _settings.Save();
        t.Refresh();
        if (t.IsOn) LogChange($"{t.Title}: ligado");
        if (!t.IsOn) MessageBox.Show("O Windows não aceitou a mudança (pode exigir administrador).", t.Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        else if (t.NeedsRestart) MessageBox.Show("Aplicado. Reinicie o PC para valer.", t.Title, MessageBoxButton.OK, MessageBoxImage.Information);
        RunCheckup();
    }
}
