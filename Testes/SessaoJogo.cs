using System.Diagnostics;
using System.IO;
using ResetExplode;

namespace Testes;

internal static class SessaoJogo
{
    public static void Run()
    {

        var rnd = new Random(1);
        // 3 min a ~100 FPS estável com pequena variação
        List<double> smooth = Enumerable.Range(0, 18000).Select(_ => 9.5 + rnd.NextDouble()).ToList();
        var s = GameSessionReport.Summarize(smooth);
        T.Assert(Math.Abs(s.AvgFps - 100) < 2 && s.Low1 > 95 && s.Low01 > 94 && s.Stutters == 0 && s.Steady);

        // mesma sessão com 60 engasgos de 50 ms
        var st = smooth.ToList(); for (int i = 0; i < 60; i++) st[i * 300] = 50;
        var s2 = GameSessionReport.Summarize(st);
        T.Assert(s2.Stutters == 60 && s2.StuttersPerMin > 15 && s2.Low01 < s2.Low1 * 0.5, $"{s2}");

        // variado (sem trava), 1% low ruim
        List<double> rough = Enumerable.Range(0, 12000).Select(i => i % 50 == 0 ? 22.0 : 6 + rnd.NextDouble() * 6).ToList();
        var s3 = GameSessionReport.Summarize(rough);
        T.Assert(!s3.Steady && s3.Low1 < s3.AvgFps * 0.6);

        // Diagnóstico
        var cap = GameSessionReport.Diagnose(s, Limiter.Capped, 60, 65, "AMD Ryzen 7 5700X");
        T.Assert(cap.Title.StartsWith("FPS limitado em ~100"));
        var cpuD = GameSessionReport.Diagnose(s3, Limiter.Cpu, 70, 65, "AMD Ryzen 7 5700X 8-Core Processor");
        T.Assert(cpuD.Title.StartsWith("Processador") && cpuD.Bios.Single().Title.Contains("PBO") && cpuD.Bios[0].Fix == "nav:NavOc" && cpuD.Steps.Any(x => x.Contains("XMP")));
        var intel = GameSessionReport.Diagnose(s3, Limiter.Cpu, 70, 65, "Intel Core i5-12400F");
        T.Assert(intel.Bios[0].Title.Contains("energia"));
        var gpuD = GameSessionReport.Diagnose(s2, Limiter.Gpu, 98, 84, "x");
        T.Assert(gpuD.Title.StartsWith("Placa de vídeo") && gpuD.Bios.Count == 0 && gpuD.Findings.Any(f => f.StartsWith("Engasgos")) && gpuD.Findings.Any(f => f.Contains("84 °C")) && gpuD.Steps.Any(x => x.Contains("shader")));
        // Steady mas GPU em 98%: não é trava, é GPU no limite
        T.Assert(GameSessionReport.Diagnose(s, Limiter.Gpu, 98, 70, "x").Title.StartsWith("Placa de vídeo"));
        var shortD = GameSessionReport.Diagnose(GameSessionReport.Summarize(smooth.Take(100).ToList()), Limiter.Gpu, 98, 70, "x");
        T.Assert(shortD.Title.StartsWith("Poucos"));
        T.Assert(GameSessionReport.Summarize([]).Frames == 0);

        // Ajustes ordenados pelo problema
        var all = new List<CheckFinding> {
            new(false, "Plano de energia: Alto desempenho", ""), new(false, "Resizable BAR desligado", ""), new(true, "Dual channel ativo", ""),
            new(false, "XMP/EXPO provavelmente desligado", ""), new(null, "Tela virtual", "") };
        var rc = GameSessionReport.RankFixes(all, Limiter.Cpu, false);
        T.Assert(rc.Count == 3 && rc[0].Title.StartsWith("Plano") && rc[1].Title.StartsWith("XMP") && rc[2].Title.StartsWith("Resizable"));
        var rg = GameSessionReport.RankFixes(all, Limiter.Gpu, false);
        T.Assert(rg[0].Title.StartsWith("Resizable"));

        // Antes/depois
        var t0 = new DateTime(2026, 12, 1, 20, 0, 0);
        var hist = new List<GameSessionRecord> { new(t0, "Deadlock", 100, 60, 40, 8, "x"), new(t0.AddDays(1), "cs2", 300, 200, 150, 1, "x") };
        var now = new GameSessionRecord(t0.AddDays(2), "deadlock", 110, 78, 41, 2, "x");
        string? cmp = GameSessionReport.Compare(hist, now);
        T.Assert(cmp != null && cmp.Contains("médio 100 → 110 (+10%)") && cmp.Contains("1% low 60 → 78 (+30%)") && cmp.Contains("8 → 2"), cmp);
        T.Assert(GameSessionReport.Compare(hist, now with { Game = "TFT" }) == null);

        // Gráfico mantém os picos; escolha do jogo ignora o próprio app e o dwm
        var ds = GameSessionReport.Downsample(st, 600);
        T.Assert(ds.Count == 600 && ds.Count(x => x == 50) == 60);
        var rec = new Dictionary<int, List<double>> { [1] = new(new double[5000]), [2] = new(new double[900]), [3] = new(new double[9000]) };
        T.Assert(GameSessionReport.PickGame(rec, p => p == 3 ? "dwm" : "jogo", self: 1) == 2);
        T.Assert(GameSessionReport.PickGame(new(), p => "", 1) == null);


        // Antes/depois com e sem Modo jogo
        var hs = new List<GameSessionRecord> { new(new DateTime(2026, 12, 1), "cs2", 100, 60, 40, 3, "GPU") };
        var withGm = GameSessionReport.Compare(hs, new GameSessionRecord(new DateTime(2026, 12, 2), "CS2", 110, 78, 50, 1, "GPU", true));
        T.Assert(withGm!.Contains("Modo jogo ligado") && withGm.Contains("1% low 60 → 78 (+30%)") && withGm.StartsWith("MELHOROU: 1% low +30%"), withGm);
        T.Assert(!GameSessionReport.Compare(hs, new GameSessionRecord(new DateTime(2026, 12, 2), "cs2", 100, 60, 40, 3, "GPU"))!.Contains("Modo jogo"));

        // Veredito: ±5% é ruído; engasgos contam
        GameSessionRecord S(double avg, double low, double st, string drv = "", int ram = 0, int day = 1) => new(new DateTime(2026, 12, day, 20, 0, 0), "cs2", avg, low, low * 0.7, st, "GPU", false, drv, ram);
        T.Assert(GameSessionReport.Verdict(S(100, 60, 2), S(103, 62, 2)).StartsWith("SEM DIFERENÇA"));
        T.Assert(GameSessionReport.Verdict(S(100, 60, 2), S(100, 50, 2)).StartsWith("PIOROU: 1% low -17%"));
        T.Assert(GameSessionReport.Verdict(S(100, 60, 2), S(112, 60, 2)).StartsWith("MELHOROU: FPS médio +12%"));
        T.Assert(GameSessionReport.Verdict(S(100, 60, 6), S(100, 60, 2)).StartsWith("MELHOROU: menos engasgos"));
        T.Assert(GameSessionReport.Verdict(S(100, 60, 0.2), S(100, 60, 0.6)).StartsWith("SEM DIFERENÇA"), "0,2→0,6/min é pouco");
        T.Assert(GameSessionReport.Verdict(S(100, 60, 2), S(115, 50, 2)).StartsWith("RESULTADO MISTO"));
        // O que mudou: só ajustes entre as duas sessões; driver e RAM mudados fora do app
        var before = S(100, 60, 2, "566.14", 2400, 1);
        var after = S(100, 70, 2, "571.96", 3200, 3);
        var chg = new[] { new ChangeRecord(new DateTime(2026, 11, 30), "antigo"), new ChangeRecord(new DateTime(2026, 12, 2), "Otimização de tela cheia: desligado"),
                          new ChangeRecord(new DateTime(2026, 12, 2, 1, 0, 0), "Otimização de tela cheia: desligado"), new ChangeRecord(new DateTime(2026, 12, 4), "depois") };
        var c2 = GameSessionReport.Compare(new[] { before }, after, chg)!;
        T.Assert(c2.Contains("Otimização de tela cheia: desligado; driver da placa de vídeo 566.14 → 571.96; memória RAM 2400 → 3200 MHz")
                     && !c2.Contains("antigo") && !c2.Contains("depois") && c2.Split('\n').Length == 3, c2);
        var c3 = GameSessionReport.Compare(new[] { before }, S(90, 50, 2, "", 0, 3), chg.Take(1))!;
        T.Assert(c3.StartsWith("PIOROU") && c3.Contains("Nenhum ajuste registrado") && !c3.Contains("Restaurar"), c3);
        var c4 = GameSessionReport.Compare(new[] { before }, S(90, 50, 2, "", 0, 3), chg)!;
        T.Assert(c4.Contains("Restaurar originais"), c4);
        // Driver NVIDIA no formato do painel; antigo JSON sem os campos novos
        T.Assert(GameSessionReport.FriendlyDriver("NVIDIA", "32.0.15.6614") == "566.14" && GameSessionReport.FriendlyDriver("NVIDIA", "31.0.15.5222") == "552.22");
        T.Assert(GameSessionReport.FriendlyDriver("Advanced Micro Devices, Inc.", "31.0.24033.1003") == "31.0.24033.1003");
        var old = System.Text.Json.JsonSerializer.Deserialize<GameSessionRecord>("""{"Date":"2026-12-01T20:00:00","Game":"cs2","AvgFps":100,"Low1":60,"Low01":40,"StuttersPerMin":2,"Limiter":"GPU","GameMode":true}""")!;
        T.Assert(old.Driver == "" && old.RamMhz == 0 && old.GameMode);
    }
}
