namespace ResetExplode;

/// <summary>Alerta em segundo plano. Nav é a página que abre ao clicar no aviso.</summary>
public sealed record AlertMsg(string Title, string Text, string Nav);

/// <summary>
/// Regras dos alertas em segundo plano: temperatura alta (só sob carga), queda ou reinício novo, erro de hardware e disco com
/// sinais de falha. Aqui só as decisões; quem lê os sensores e mostra o aviso é a janela.
/// </summary>
public sealed class AlertRules
{
    // Mesmo limite da CPU usado pela Sessão de jogo (BottleneckAnalyzer). GPU: as NVIDIA cortam o clock a partir de ~83-87 °C;
    // o "hot spot" (junção) das AMD aguenta até ~110 °C, então 105 já é sinal claro de pasta ou ventilação ruim.
    public const float CpuLimit = 95, GpuLimit = 87, HotspotLimit = 105;
    public static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(30);

    private readonly Dictionary<string, int> _streak = new();
    private readonly Dictionary<string, DateTime> _last = new();

    /// <summary>Duas leituras seguidas acima do limite (~30 s, não um pico de um segundo). Depois disso, no máximo um aviso a cada 30 min por sensor.</summary>
    public AlertMsg? Temp(string key, string name, float? value, float limit, DateTime now, string text, string nav)
    {
        if (value is not float v || v < limit) { _streak[key] = 0; return null; }
        int n = _streak[key] = _streak.GetValueOrDefault(key) + 1;
        if (n < 2) return null;
        if (_last.TryGetValue(key, out var t) && now - t < Cooldown) return null;
        _last[key] = now;
        return new AlertMsg($"{name} a {v:0} °C", text, nav);
    }

    /// <summary>Desligamentos inesperados registrados depois da última verificação (o Windows grava no boot seguinte).</summary>
    public static AlertMsg? Crashes(IEnumerable<CrashEvent> events, DateTime since)
    {
        var news = events.Where(e => e.Boot > since).OrderByDescending(e => e.Boot).ToList();
        if (news.Count == 0) return null;
        var e = news[0];
        string title = news.Count == 1 ? $"O PC desligou sem avisar: {e.Title.ToLowerInvariant()}" : $"O PC desligou sem avisar {news.Count} vezes";
        return new AlertMsg(title, $"Último em {e.When}. {e.Detail}", "NavCrash");
    }

    public static AlertMsg? Hardware(HardwareErrors hw)
    {
        if (hw.Total == 0) return null;
        var parts = new List<string>();
        if (hw.Whea > 0) parts.Add($"{hw.Whea} erro(s) de hardware (WHEA): CPU, RAM ou PCIe instáveis. Se usa overclock ou XMP, desfaça e teste a RAM.");
        if (hw.GpuResets > 0) parts.Add($"{hw.GpuResets} reinício(s) do driver de vídeo: costuma ser overclock/undervolt da placa ou driver.");
        return new AlertMsg("Erros de hardware detectados", string.Join(" ", parts), "NavCrash");
    }

    /// <summary>Disco em Atenção ou Crítico que ainda não foi avisado nesse estado (chave: série + estado).</summary>
    public static AlertMsg? Disks(IEnumerable<DiskHealthCard> cards, ICollection<string> alerted)
    {
        foreach (var c in cards.Where(c => c.Verdict is DiskVerdict.Warning or DiskVerdict.Critical))
        {
            string key = $"{(c.Serial.Length > 0 ? c.Serial : c.Title)}|{c.Verdict}";
            if (alerted.Contains(key)) continue;
            alerted.Add(key);
            string what = c.Verdict == DiskVerdict.Critical ? "pode falhar: faça backup já" : "mostra sinais de desgaste";
            return new AlertMsg($"Disco {c.Title} {what}", c.Reasons.Length > 0 ? c.Reasons : c.VerdictText, "NavDisks");
        }
        return null;
    }
}
