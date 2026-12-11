using System.Windows;

namespace ResetExplode;

/// <summary>Aba RESET DESEMPENHO · Assistente UV/OC. Só leitura: nunca altera a placa de vídeo.</summary>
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
            (_tuneState, _tuneSignals) = await Task.Run(() => (GpuTuneAdvisor.ReadState(), GpuTuneAdvisor.ReadSignals()));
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
        var a = GpuTuneAdvisor.Advise(_tuneState, _tuneSignals, TuneUv.IsChecked == true, TuneOcCore.IsChecked == true, TuneOcMem.IsChecked == true);
        TuneVerdict.Text = a.Verdict;
        TuneSteps.ItemsSource = a.Steps.Select((s, i) => $"{i + 1}. {s}").ToList();
        TuneReference.Text = a.Reference;
        TuneMethod.ItemsSource = a.Method.Select((s, i) => $"{i + 1}. {s}").ToList();
    }

    private void BtnTuneScan_Click(object sender, RoutedEventArgs e) => RunTune();
    private void TuneOption_Click(object sender, RoutedEventArgs e) => ShowTuneAdvice();
    private void TuneStress_Click(object sender, RoutedEventArgs e) => NavStress.IsChecked = true;
    private void TuneCrash_Click(object sender, RoutedEventArgs e) => NavCrash.IsChecked = true;
}
