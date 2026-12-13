using System.Diagnostics;
using System.IO;
using ResetExplode;

namespace Testes;

internal static class Temperaturas
{
    public static void Run()
    {
        string path = Path.Combine(Path.GetTempPath(), "melhoraai-temp-" + Guid.NewGuid().ToString("N") + ".csv");
        var h = new TempHistory(path);
        var t0 = new DateTime(2026, 12, 1, 20, 0, 10);
        h.Add(t0, 60, 70, 80, 40, 90);
        h.Add(t0.AddSeconds(15), 65, 0, 200, 60, null);      // 0 e 200 °C = leitura com defeito
        h.Add(t0.AddSeconds(30), null, 72, null, null, 80);
        h.Add(t0.AddMinutes(1), 50, 60, null, 10, 10);       // virou o minuto: grava o anterior
        var lines = File.ReadAllLines(path);
        T.Assert(lines.Length == 1 && lines[0] == "2026-12-01T20:00,65,72,80,50,85", lines[0]);
        h.Flush(); h.Flush();                                  // segundo Flush não duplica
        T.Assert(File.ReadAllLines(path).Length == 2);
        File.AppendAllText(path, "lixo\n2026-10-01T10:00,50,50,,1,1\n2026,1\n");
        var l = h.Load(new DateTime(2026, 12, 2));
        T.Assert(l.Count == 2 && File.ReadAllLines(path).Length == 2, "linhas velhas e quebradas saem");
        T.Assert(TempHistory.Parse("2026-12-01T20:00,,,,,") is { CpuT: null, GpuT: null });
        File.Delete(path);

        // Gráfico: maior valor de cada faixa, buraco = null
        var data = new List<TempMinute> { new(t0, 50, 60, null, 0, 0), new(t0.AddMinutes(1), 70, 65, null, 0, 0), new(t0.AddHours(23), 40, 90, null, 0, 0) };
        var (c, g) = TempHistory.Series(data, t0, t0.AddDays(1), 24);
        T.Assert(c[0] == 70 && g[0] == 65 && c[1] == null && g[23] == 90);
        // Resumo: pico e tempo acima do limite
        var sum = TempHistory.Summary(data, t0, t0.AddDays(1));
        T.Assert(sum[1] == "Placa de vídeo: máxima 90 °C em 02/12 19:00 · 1 min acima de 87 °C", sum[1]);
        T.Assert(TempHistory.Summary(data, t0.AddDays(5), t0.AddDays(6))[0].StartsWith("Sem leituras"));
        // Tendência: 12 dias com jogo, +8 °C no fim
        var trend = new List<TempMinute>();
        for (int d = 0; d < 12; d++)
            for (int m = 0; m < 30; m++)
                trend.Add(new(t0.AddDays(d).AddMinutes(m), 70, (d < 6 ? 72 : 80) + m % 3, null, 30, 95));
        var tr = TempHistory.Trend(trend, "Placa de vídeo", x => x.GpuT, TempHistory.GpuBusy);
        T.Assert(tr != null && tr.StartsWith("Placa de vídeo: 8 °C a mais") && tr.Contains("73 → 81"), tr);
        T.Assert(TempHistory.Trend(trend, "Processador", x => x.CpuT, TempHistory.CpuBusy) == null, "CPU nunca em uso pesado");
        T.Assert(TempHistory.Trend(trend.Take(150).ToList(), "x", x => x.GpuT, TempHistory.GpuBusy) == null, "poucos dias");
        var flat = trend.Select(x => x with { GpuT = 75 }).ToList();
        T.Assert(TempHistory.Trend(flat, "Placa de vídeo", x => x.GpuT, TempHistory.GpuBusy)!.Contains("estável"));
    }
}
