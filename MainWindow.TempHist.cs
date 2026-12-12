using System.IO;
using System.Windows;
using System.Windows.Media;
using LibreHardwareMonitor.Hardware;

namespace ResetExplode;

/// <summary>Histórico de temperatura no Painel: grava junto com as leituras que o app já faz e mostra 24 h, 7 ou 30 dias.</summary>
public partial class MainWindow
{
    private readonly TempHistory _tempHist = new(Path.Combine(AppSettings.Folder, "temperaturas.csv"));
    private int _tempDays = 1;
    private bool _tempBusy;

    /// <summary>Chamado depois de cada leitura dos sensores. Testes e benchmarks do app esquentam de propósito: ficam de fora.</summary>
    private void RecordTemp()
    {
        if (!_monitor.IsOpen || TestRunning || BenchRunning || _gpuBenchActive) return;
        _tempHist.Add(DateTime.Now, _monitor.CpuTemperature, MainGpuTemp(), GpuRow(SensorType.Temperature, "GPU Hot Spot")?.RawValue,
                      _monitor.CpuLoad, MainGpuLoad());
    }

    private async void TempRange_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string d } && int.TryParse(d, out int days)) _tempDays = days;
        await ShowTempHistoryAsync();
    }

    private async Task ShowTempHistoryAsync()
    {
        if (_tempBusy) return;
        _tempBusy = true;
        try
        {
            foreach (var b in new[] { TempRange1, TempRange7, TempRange30 })
                b.Opacity = (string)b.Tag == _tempDays.ToString() ? 1 : 0.5;
            _tempHist.Flush(); // inclui o minuto em andamento
            var now = DateTime.Now;
            var from = now.AddDays(-_tempDays);
            var (list, cpu, gpu, summary, trends) = await Task.Run(() =>
            {
                var l = _tempHist.Load(now);
                var (c, g) = TempHistory.Series(l, from, now, 240);
                var t = new[]
                {
                    TempHistory.Trend(l, "Placa de vídeo", m => m.GpuT, TempHistory.GpuBusy),
                    TempHistory.Trend(l, "Processador", m => m.CpuT, TempHistory.CpuBusy),
                }.Where(x => x != null).Select(x => x!).ToList();
                return (l, c, g, TempHistory.Summary(l, from, now), t);
            });
            float top = new[] { cpu, gpu }.SelectMany(s => s).Where(v => v != null).Select(v => v!.Value).DefaultIfEmpty(80).Max();
            double hi = Math.Max(100, Math.Ceiling((top + 5) / 10) * 10), lo = 20;
            TempCpuLine.Data = Line(cpu, lo, hi);
            TempGpuLine.Data = Line(gpu, lo, hi);
            TempScale.Text = $"{lo:0}–{hi:0} °C · {(_tempDays == 1 ? "últimas 24 h" : $"últimos {_tempDays} dias")}";
            TempSummary.ItemsSource = summary;
            TempTrend.Text = trends.Count > 0 ? string.Join("\n", trends)
                : list.Count == 0 ? ""
                : "A comparação com os dias anteriores aparece depois de uns 10 dias de uso (jogos ou programas pesados).";
        }
        catch (Exception ex) { TempTrend.Text = "Não foi possível ler o histórico: " + ex.Message; }
        finally { _tempBusy = false; }
    }

    /// <summary>Linha no quadro de 600×100; buracos (sem leitura) interrompem a linha em vez de ligar pontos distantes.</summary>
    private static Geometry Line(List<float?> v, double lo, double hi)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            bool open = false;
            for (int i = 0; i < v.Count; i++)
            {
                if (v[i] is not float t) { open = false; continue; }
                var p = new Point(i * 600.0 / Math.Max(1, v.Count - 1), 100 - Math.Clamp((t - lo) / (hi - lo), 0, 1) * 100);
                if (!open) { c.BeginFigure(p, false, false); c.LineTo(p, true, false); open = true; }
                else c.LineTo(p, true, false);
            }
        }
        g.Freeze();
        return g;
    }
}
