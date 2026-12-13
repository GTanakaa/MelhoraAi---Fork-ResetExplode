using System.Windows;

namespace ResetExplode;

/// <summary>Aba MELHORA FERRAMENTAS · Quedas e reinícios.</summary>
public partial class MainWindow
{
    private async void ScanCrashes()
    {
        BtnCrashScan.IsEnabled = false;
        CrashVerdict.Text = "Analisando o registro de eventos...";
        try
        {
            var r = await Task.Run(() => CrashDiagnostics.Analyze());
            if (r.Error != null) { CrashVerdict.Text = $"Não foi possível ler o registro de eventos: {r.Error}"; return; }
            CrashVerdict.Text = r.Verdict;
            CrashFacts.Text = $"Telas azuis salvas: {r.Dumps}{(r.DumpsEnabled ? "" : " (gravação desligada)")}  ·  " +
                              $"Erros de hardware (WHEA): {r.Hw.Whea}  ·  Reinícios do driver de vídeo: {r.Hw.GpuResets}";
            CrashList.ItemsSource = r.Events;
            CrashSummary.Text = r.Events.Count == 0 ? "NENHUM DESLIGAMENTO INESPERADO" : $"{r.Events.Count} DESLIGAMENTOS INESPERADOS";
            ShowRepairTip(r.Events.Count(ev => ev.Title.StartsWith("Tela azul")));
        }
        catch (Exception ex) { CrashVerdict.Text = $"Falha na análise: {ex.Message}"; }
        finally { BtnCrashScan.IsEnabled = true; }
    }

    private void BtnCrashScan_Click(object sender, RoutedEventArgs e) => ScanCrashes();
}
