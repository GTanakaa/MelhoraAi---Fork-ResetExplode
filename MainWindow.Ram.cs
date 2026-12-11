using System.Diagnostics;
using System.Windows;

namespace ResetExplode;

/// <summary>Aba MELHORA AÍ · Memória RAM.</summary>
public partial class MainWindow
{
    private async void ScanRam()
    {
        RamSummary.Text = "PENTES · lendo...";
        try
        {
            var (mods, findings, test) = await Task.Run(() =>
            {
                var m = RamCheck.Modules();
                var f = RamCheck.Check(m);
                try { f.Add(RamCheck.PageFile(RamCheck.ReadPageFile())); }
                catch (Exception ex) { f.Add(new(null, "Memória virtual", $"Não foi possível ler a configuração ({ex.Message}).")); }
                return (m, f, RamCheck.LastWindowsTest());
            });
            RamModules.ItemsSource = mods;
            RamFindings.ItemsSource = findings;
            RamSummary.Text = $"PENTES · {mods.Count} · {mods.Sum(m => m.Gb):0} GB";
            RamWinTest.Text = $"Último teste do Windows: {test}";
        }
        catch (Exception ex) { RamSummary.Text = $"PENTES · não foi possível ler ({ex.Message})"; }
    }

    private void BtnRamScan_Click(object sender, RoutedEventArgs e) => ScanRam();

    private void BtnRamStress_Click(object sender, RoutedEventArgs e) => NavStress.IsChecked = true;

    private void BtnRamWinTest_Click(object sender, RoutedEventArgs e)
    {
        // mdsched abre a janela do próprio Windows: o usuário escolhe reiniciar agora ou no próximo boot. Nada reinicia sem ele confirmar.
        try { Process.Start(new ProcessStartInfo("mdsched.exe") { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show($"Não foi possível abrir o Diagnóstico de Memória do Windows: {ex.Message}", "Memória RAM"); }
    }
}
