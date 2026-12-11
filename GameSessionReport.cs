using System.Text.RegularExpressions;

namespace ResetExplode;

/// <summary>Números de uma sessão a partir do tempo de cada quadro (ms).</summary>
public sealed record FrameSummary(int Frames, double Seconds, double AvgFps, double Low1, double Low01,
                                  double MedianMs, int Stutters, double StuttersPerMin, bool Steady);

/// <summary>Uma sessão salva, para comparar antes/depois.</summary>
public sealed record GameSessionRecord(DateTime Date, string Game, double AvgFps, double Low1, double Low01,
                                       double StuttersPerMin, string Limiter, bool GameMode = false);

public sealed record SessionDiagnosis(string Title, List<string> Findings, List<string> Steps, List<CheckFinding> Bios);

/// <summary>
/// Sessão de jogo: médio, 1% low e 0,1% low (percentis 99 e 99,9 do frametime, como no overlay),
/// engasgos, e o que fazer com base no limitador medido.
/// </summary>
public static class GameSessionReport
{
    public static FrameSummary Summarize(IReadOnlyList<double> ms)
    {
        if (ms.Count == 0) return new(0, 0, 0, 0, 0, 0, 0, 0, false);
        var sorted = ms.OrderBy(x => x).ToArray();
        double P(double q) => sorted[(int)Math.Min(sorted.Length - 1, Math.Floor(sorted.Length * q))];
        double total = ms.Sum(), median = P(0.5);
        // Engasgo: quadro bem mais demorado que o normal e perceptível (mais que 2,5× a mediana e 8 ms acima dela).
        int stutters = ms.Count(x => x > median * 2.5 && x > median + 8);
        double minutes = total / 60_000;
        // Frametime quase constante: típico de trava de FPS / V-Sync (o jogo espera, não é limitado por hardware).
        bool steady = median > 0 && (P(0.95) - P(0.05)) / median < 0.16;
        return new(ms.Count, total / 1000, total > 0 ? ms.Count * 1000 / total : 0, 1000 / P(0.99), 1000 / P(0.999),
                   median, stutters, minutes > 0 ? stutters / minutes : 0, steady);
    }

    /// <param name="main">Limitador predominante nas amostras de sensores.</param>
    public static SessionDiagnosis Diagnose(FrameSummary f, Limiter main, double? gpuLoadAvg, double? gpuTempMax, string cpu)
    {
        var findings = new List<string>();
        var steps = new List<string>();
        var bios = new List<CheckFinding>();

        if (f.Frames < 300 || f.Seconds < 20)
            return new("Poucos quadros para analisar",
                [$"Só {f.Frames} quadros em {f.Seconds:0} s."],
                ["Deixe o jogo na tela (em primeiro plano) e jogue pelo menos 1 minuto durante a gravação.",
                 "Jogos com anticheat pesado ou em Vulkan/OpenGL podem não informar os quadros ao Windows."], bios);

        bool capped = f.Steady && main != Limiter.Gpu && (gpuLoadAvg ?? 0) < 90;
        Limiter kind = capped ? Limiter.Capped : main;
        bool stutter = f.StuttersPerMin >= 5 || f.Low01 < f.Low1 * 0.5;
        bool unstable = f.Low1 < f.AvgFps * 0.6;
        bool ryzen = cpu.Contains("Ryzen", StringComparison.OrdinalIgnoreCase);

        string title = kind switch
        {
            Limiter.Capped => $"FPS limitado em ~{Math.Round(f.AvgFps):0} (trava de FPS ou V-Sync)",
            Limiter.Gpu => "Placa de vídeo no limite (o esperado)",
            Limiter.Cpu => "Processador segurando o FPS",
            Limiter.Vram => "Memória da placa de vídeo cheia",
            Limiter.Ram => "Memória RAM cheia",
            Limiter.Thermal => "Temperatura derrubando o desempenho",
            _ => "Sessão analisada",
        };

        if (gpuLoadAvg is double g) findings.Add($"GPU em {g:0}% de uso, em média.");
        if (stutter) findings.Add($"Engasgos: {f.Stutters} ({f.StuttersPerMin:0.#} por minuto). O 0,1% low ({f.Low01:0}) ficou bem abaixo do 1% low ({f.Low1:0}).");
        else findings.Add(unstable ? $"Sem engasgos fortes ({f.StuttersPerMin:0.#} por minuto), mas o FPS oscila bastante."
                                   : $"Poucos engasgos ({f.StuttersPerMin:0.#} por minuto): o jogo está fluido.");
        if (unstable) findings.Add($"FPS irregular: o 1% low é só {100 * f.Low1 / f.AvgFps:0}% da média. Quedas assim se sentem mais que um FPS médio menor.");
        if (gpuTempMax >= 83) findings.Add($"GPU chegou a {gpuTempMax:0} °C.");

        switch (kind)
        {
            case Limiter.Capped:
                steps.Add("Se o limite é a frequência do monitor (V-Sync/G-Sync/FreeSync) ou um limite que você colocou, está tudo certo: FPS estável é o ideal.");
                steps.Add("Se esperava mais FPS: confira V-Sync e limite de FPS no jogo e no painel da placa de vídeo, e se o monitor está na frequência máxima.");
                break;
            case Limiter.Gpu:
                steps.Add("Mais FPS: baixe as opções mais pesadas (sombras, iluminação/ray tracing, volumétricos) ou ative DLSS/FSR/XeSS em Qualidade.");
                steps.Add("Lows mais estáveis: limite o FPS uns 3–5 abaixo do que o jogo costuma fazer e ative NVIDIA Reflex / AMD Anti-Lag se o jogo tiver.");
                steps.Add("Undervolt deixa a placa mais fria e com clock mais estável no mesmo consumo (Assistente UV/OC).");
                break;
            case Limiter.Cpu:
                steps.Add("Subir resolução ou gráficos quase não custa FPS agora: aproveite. Para ganhar FPS, baixe o que pesa na CPU (distância de visão, multidões, física, sombras de muitos objetos).");
                steps.Add("Feche navegador, gravação e programas em segundo plano durante o jogo.");
                steps.Add("Limitar o FPS um pouco abaixo da média deixa os lows bem mais estáveis quando a CPU é o limite.");
                bios.Add(new(null, ryzen ? "BIOS: PBO e Curve Optimizer (Ryzen)" : "BIOS: limites de energia da CPU",
                    ryzen ? "Com o processador no limite, o PBO com Curve Optimizer negativo costuma dar 3–8% a mais em jogos sem esquentar mais. Siga o guia passo a passo e teste a estabilidade depois."
                          : "Confira se a BIOS não está limitando a energia do processador (Power Limits / Intel Default Settings) e se o plano de energia está em Alto desempenho.")
                    { FixLabel = "GUIA NA BIOS", Fix = "nav:NavOc" });
                break;
            case Limiter.Vram:
                steps.Add("Baixe a qualidade das texturas um nível (é o que mais ocupa a memória de vídeo) ou a resolução. Feche navegadores com vídeo, que também usam VRAM.");
                break;
            case Limiter.Ram:
                steps.Add("Feche navegador e outros programas antes de jogar. Se acontece sempre, o ganho real é mais RAM (2 pentes iguais).");
                break;
            case Limiter.Thermal:
                steps.Add("Siga o caminho de placa esquentando no Assistente UV/OC: limitar FPS, undervolt, limite de energia e curva da ventoinha.");
                steps.Add("Limpe o pó do gabinete e confira se as ventoinhas puxam ar frio pela frente e jogam o quente para fora.");
                break;
        }
        if (stutter)
        {
            steps.Add("Engasgos: jogue o mesmo trecho duas vezes. Se só a primeira engasga, é compilação de shader (normal nas primeiras partidas após atualizar jogo ou driver).");
            steps.Add("Se os engasgos começaram depois de atualizar o driver ou trocar de placa, limpe o cache de shaders em MELHORA OTIMIZA → Limpeza de disco.");
            steps.Add("Deixe o jogo num SSD, desligue a gravação em segundo plano (Game DVR) e feche overlays que não usa.");
        }
        if (kind == Limiter.Cpu || unstable || stutter)
            steps.Add("Lows ruins com a GPU sobrando quase sempre melhoram com a memória RAM no XMP/EXPO e em dual channel (veja os ajustes abaixo).");

        return new(title, findings, steps, bios);
    }

    /// <summary>Ajustes pendentes deste PC, os ligados ao problema medido primeiro.</summary>
    public static List<CheckFinding> RankFixes(IEnumerable<CheckFinding> all, Limiter main, bool stutter)
    {
        string[] keys = main switch
        {
            Limiter.Cpu => ["XMP", "canal", "velocidade", "Pentes", "Capacidades", "energia", "Modo de Jogo", "PCIe"],
            Limiter.Gpu => ["Resizable", "PCIe", "Agendamento", "HAGS", "Monitor"],
            Limiter.Vram or Limiter.Ram => ["Memória virtual", "Memória quase", "canal", "Resizable"],
            Limiter.Thermal => ["energia"],
            _ => ["Monitor"],
        };
        if (stutter) keys = [.. keys, "Game DVR", "gravação", "Disco", "Memória virtual", "XMP"];
        bool Hit(CheckFinding c) => keys.Any(k => c.Title.Contains(k, StringComparison.OrdinalIgnoreCase));
        return all.Where(c => c.Ok == false).OrderBy(c => Hit(c) ? 0 : 1).ToList();
    }

    /// <summary>Texto de antes/depois contra a última sessão do mesmo jogo, ou null se não houver.</summary>
    public static string? Compare(IEnumerable<GameSessionRecord> history, GameSessionRecord now)
    {
        var prev = history.Where(h => h.Date < now.Date && string.Equals(h.Game, now.Game, StringComparison.OrdinalIgnoreCase))
                          .OrderByDescending(h => h.Date).FirstOrDefault();
        if (prev == null) return null;
        static string D(string name, double a, double b) => $"{name} {a:0} → {b:0} ({(a > 0 ? (b - a) / a * 100 : 0):+0;-0;0}%)";
        string mode = prev.GameMode == now.GameMode ? "" : now.GameMode ? " (antes sem, agora com o Modo jogo)" : " (antes com, agora sem o Modo jogo)";
        return $"Comparado com {prev.Date:dd/MM HH:mm}{mode}: {D("médio", prev.AvgFps, now.AvgFps)} · {D("1% low", prev.Low1, now.Low1)} · " +
               $"{D("0,1% low", prev.Low01, now.Low01)} · engasgos/min {prev.StuttersPerMin:0.#} → {now.StuttersPerMin:0.#}";
    }

    /// <summary>Até n pontos para o gráfico: o maior frametime de cada faixa, para os picos (engasgos) não sumirem.</summary>
    public static List<double> Downsample(IReadOnlyList<double> ms, int n)
    {
        if (ms.Count <= n) return ms.ToList();
        var r = new List<double>(n);
        for (int i = 0; i < n; i++)
        {
            int a = (int)((long)i * ms.Count / n), b = (int)((long)(i + 1) * ms.Count / n);
            double m = 0;
            for (int j = a; j < b; j++) m = Math.Max(m, ms[j]);
            r.Add(m);
        }
        return r;
    }

    /// <summary>Processo do jogo: o que mais apresentou quadros, ignorando o próprio app e o compositor do Windows.</summary>
    public static int? PickGame(Dictionary<int, List<double>> rec, Func<int, string> name, int self) =>
        rec.Where(kv => kv.Key != self && !Regex.IsMatch(name(kv.Key), "^(dwm|explorer)$", RegexOptions.IgnoreCase))
           .OrderByDescending(kv => kv.Value.Count).Select(kv => (int?)kv.Key).FirstOrDefault();
}
