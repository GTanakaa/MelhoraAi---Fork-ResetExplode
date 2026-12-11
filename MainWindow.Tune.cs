using System.Windows;

namespace ResetExplode;

/// <summary>Aba MELHORA DESEMPENHO · Assistente UV/OC. Só leitura: nunca altera a placa de vídeo.</summary>
public partial class MainWindow
{
    private TuneState? _tuneState;
    private List<GpuSignal> _tuneSignals = [];

    private async void RunTune()
    {
        BtnTuneScan.IsEnabled = false;
        TuneVerdict.Text = "Lendo o registro do Windows...";
        try
        {
            List<TuneTool> tools;
            (_tuneState, _tuneSignals, tools) = await Task.Run(() =>
            {
                var st = GpuTuneAdvisor.ReadState();
                return (st, GpuTuneAdvisor.ReadSignals(), GpuTuneAdvisor.Tools(st));
            });
            TuneTools.ItemsSource = tools;
            // Offset visível pelo driver já conta como ajuste; o resto o usuário marca.
            if (_tuneState.CoreOffset > 0) TuneOcCore.IsChecked = true;
            if (_tuneState.MemOffset > 0) TuneOcMem.IsChecked = true;
            TuneStateText.Text = _tuneState.Summary;
            TuneSignals.ItemsSource = _tuneSignals;
            TuneSignalsTitle.Text = _tuneSignals.Count == 0 ? "SINAIS DE INSTABILIDADE · 14 DIAS · NENHUM" : $"SINAIS DE INSTABILIDADE · 14 DIAS · {_tuneSignals.Count}";
            ShowTuneAdvice();
        }
        catch (Exception ex) { TuneVerdict.Text = $"Falha na análise: {ex.Message}"; }
        finally { BtnTuneScan.IsEnabled = true; }
    }

    private void ShowTuneAdvice()
    {
        if (_tuneState == null) return;
        var a = GpuTuneAdvisor.Advise(_tuneState, _tuneSignals, TuneUv.IsChecked == true, TuneOcCore.IsChecked == true, TuneOcMem.IsChecked == true, TuneHot.IsChecked == true);
        TuneVerdict.Text = a.Verdict;
        TuneSteps.ItemsSource = a.Steps.Select((s, i) => $"{i + 1}. {s}").ToList();
        TuneReference.Text = a.Reference;
        TuneMethod.ItemsSource = a.Method.Select((s, i) => $"{i + 1}. {s}").ToList();
    }

    private void BtnTuneScan_Click(object sender, RoutedEventArgs e) => RunTune();
    private void TuneOption_Click(object sender, RoutedEventArgs e) => ShowTuneAdvice();
    // O verificador da aba MELHORA OC dá veredito (estável/instável), temperatura máxima e erros do driver.
    private void TuneStress_Click(object sender, RoutedEventArgs e) => NavOc.IsChecked = true;
    private void TuneCrash_Click(object sender, RoutedEventArgs e) => NavCrash.IsChecked = true;

    // Abre o programa instalado; se não estiver, só abre a página oficial de download no navegador (nada é baixado pelo app).
    private void TuneTool_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: TuneTool t }) return;
        if (t.InApp) { NavOc.IsChecked = true; return; }
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(t.Exe ?? t.Download)
            { UseShellExecute = true, WorkingDirectory = t.Exe != null ? System.IO.Path.GetDirectoryName(t.Exe)! : "" });
        }
        catch (Exception ex) { MessageBox.Show($"Não foi possível abrir {t.Name}: {ex.Message}", "MELHORA AÍ", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
}
