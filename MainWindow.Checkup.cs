using System.Windows;

namespace ResetExplode;

/// <summary>Aba RESET FERRAMENTAS · Checkup.</summary>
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
}
