using System.Globalization;
using System.IO;

namespace ResetExplode;

/// <summary>Um minuto do histórico: maiores temperaturas e carga média. Null = sensor indisponível.</summary>
public sealed record TempMinute(DateTime At, float? CpuT, float? GpuT, float? HotT, float? CpuL, float? GpuL);

/// <summary>
/// Histórico de temperatura: junta as leituras que o app já faz (janela aberta ou uso pesado em segundo plano) em uma linha
/// por minuto, num CSV local de 30 dias (alguns centenas de KB). Não lê sensores sozinho e não envia nada para fora.
/// </summary>
public sealed class TempHistory
{
    public static readonly TimeSpan Keep = TimeSpan.FromDays(30);
    private readonly string _path;
    // Load roda fora da tela e pode regravar o arquivo: sem isto, um minuto gravado no meio da regravação se perderia
    private readonly object _file = new();
    private DateTime _minute = DateTime.MinValue;
    private float? _cpuT, _gpuT, _hotT;
    private double _cpuL, _gpuL;
    private int _nCpuL, _nGpuL;

    public TempHistory(string path) => _path = path;

    /// <summary>Uma leitura. Ao virar o minuto, grava o minuto anterior.</summary>
    public void Add(DateTime now, float? cpuT, float? gpuT, float? hotT, float? cpuL, float? gpuL)
    {
        var minute = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, now.Kind);
        if (minute != _minute) { Flush(); _minute = minute; }
        static float? Max(float? a, float? b) => a is null ? b : b is null ? a : Math.Max(a.Value, b.Value);
        // 0 °C ou acima de 150 °C é leitura com defeito, não temperatura
        static float? Valid(float? t) => t is > 0 and < 150 ? t : null;
        _cpuT = Max(_cpuT, Valid(cpuT)); _gpuT = Max(_gpuT, Valid(gpuT)); _hotT = Max(_hotT, Valid(hotT));
        if (cpuL is float c) { _cpuL += c; _nCpuL++; }
        if (gpuL is float g) { _gpuL += g; _nGpuL++; }
    }

    /// <summary>Grava o minuto em andamento (também ao sair do app).</summary>
    public void Flush()
    {
        if (_minute == DateTime.MinValue || (_cpuT == null && _gpuT == null)) { Reset(); return; }
        var m = new TempMinute(_minute, _cpuT, _gpuT, _hotT, _nCpuL > 0 ? (float)(_cpuL / _nCpuL) : null, _nGpuL > 0 ? (float)(_gpuL / _nGpuL) : null);
        Reset();
        lock (_file) try { File.AppendAllText(_path, Format(m) + "\n"); } catch { } // disco cheio ou arquivo em uso: perde só este minuto
    }

    private void Reset() { _cpuT = _gpuT = _hotT = null; _cpuL = _gpuL = 0; _nCpuL = _nGpuL = 0; }

    public static string Format(TempMinute m)
    {
        static string F(float? v) => v is float f ? f.ToString("0.#", CultureInfo.InvariantCulture) : "";
        return $"{m.At.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture)},{F(m.CpuT)},{F(m.GpuT)},{F(m.HotT)},{F(m.CpuL)},{F(m.GpuL)}";
    }

    public static TempMinute? Parse(string line)
    {
        var p = line.Split(',');
        if (p.Length != 6 || !DateTime.TryParseExact(p[0], "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)) return null;
        static float? F(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
        return new(at, F(p[1]), F(p[2]), F(p[3]), F(p[4]), F(p[5]));
    }

    /// <summary>Lê o arquivo; se houver linhas com mais de 30 dias, regrava sem elas.</summary>
    public List<TempMinute> Load(DateTime now)
    {
        lock (_file) return LoadLocked(now);
    }

    private List<TempMinute> LoadLocked(DateTime now)
    {
        if (!File.Exists(_path)) return new();
        var lines = File.ReadAllLines(_path);
        var all = lines.Select(Parse).Where(m => m != null).Select(m => m!).ToList();
        var keep = all.Where(m => now - m.At <= Keep && m.At <= now.AddMinutes(5)).OrderBy(m => m.At).ToList();
        if (keep.Count < lines.Length)
            try { File.WriteAllLines(_path, keep.Select(Format)); } catch { }
        return keep;
    }

    // ---------------- análise (sem disco, testável) ----------------

    /// <summary>Uso pesado: é aí que a temperatura importa (parado, qualquer PC fica frio).</summary>
    public static bool GpuBusy(TempMinute m) => m.GpuL >= 70;
    public static bool CpuBusy(TempMinute m) => m.CpuL >= 50;

    /// <summary>Pontos do gráfico: n faixas iguais no período, com a maior temperatura de cada uma (null = sem dados).</summary>
    public static (List<float?> Cpu, List<float?> Gpu) Series(IReadOnlyList<TempMinute> list, DateTime from, DateTime to, int n)
    {
        var cpu = Enumerable.Repeat<float?>(null, n).ToList();
        var gpu = Enumerable.Repeat<float?>(null, n).ToList();
        double span = (to - from).TotalMinutes;
        foreach (var m in list)
        {
            if (m.At < from || m.At > to) continue;
            int i = Math.Min(n - 1, (int)((m.At - from).TotalMinutes / span * n));
            if (m.CpuT is float c && (cpu[i] == null || c > cpu[i])) cpu[i] = c;
            if (m.GpuT is float g && (gpu[i] == null || g > gpu[i])) gpu[i] = g;
        }
        return (cpu, gpu);
    }

    /// <summary>Resumo do período: picos e tempo acima do limite em que o componente reduz o clock.</summary>
    public static List<string> Summary(IReadOnlyList<TempMinute> list, DateTime from, DateTime to)
    {
        var r = list.Where(m => m.At >= from && m.At <= to).ToList();
        if (r.Count == 0) return new() { "Sem leituras neste período. O histórico é gravado com o app aberto e durante jogos com ele perto do relógio." };
        var lines = new List<string>();
        void Peak(string name, Func<TempMinute, float?> t, double limit)
        {
            var v = r.Where(m => t(m) != null).ToList();
            if (v.Count == 0) return;
            var max = v.MaxBy(m => t(m)!.Value)!;
            int over = v.Count(m => t(m) >= limit);
            lines.Add($"{name}: máxima {t(max):0} °C em {max.At:dd/MM HH:mm}" + (over > 0 ? $" · {Dur(over)} acima de {limit:0} °C" : ""));
        }
        Peak("Processador", m => m.CpuT, AlertRules.CpuLimit);
        Peak("Placa de vídeo", m => m.GpuT, AlertRules.GpuLimit);
        Peak("Ponto mais quente da placa (hot spot)", m => m.HotT, AlertRules.HotspotLimit);
        lines.Add($"{Dur(r.Count)} gravados, {Dur(r.Count(m => GpuBusy(m) || CpuBusy(m)))} em uso pesado.");
        return lines;
    }

    private static string Dur(int minutes) => minutes < 60 ? $"{minutes} min" : $"{minutes / 60} h {minutes % 60:00} min";

    /// <summary>
    /// Tendência: temperatura típica em uso pesado (mediana do dia) nos primeiros dias gravados contra os últimos.
    /// Precisa de pelo menos 6 dias com uso pesado espalhados por 10 dias ou mais. Null = ainda sem dados suficientes.
    /// </summary>
    public static string? Trend(IReadOnlyList<TempMinute> list, string name, Func<TempMinute, float?> temp, Func<TempMinute, bool> busy)
    {
        var days = list.Where(m => busy(m) && temp(m) != null)
                       .GroupBy(m => m.At.Date)
                       .Where(g => g.Count() >= 10) // pelo menos 10 min de uso pesado no dia
                       .Select(g => (Day: g.Key, T: Median(g.Select(m => (double)temp(m)!.Value))))
                       .OrderBy(d => d.Day).ToList();
        if (days.Count < 6 || (days[^1].Day - days[0].Day).TotalDays < 10) return null;
        var first = days.Take(3).ToList();
        var last = days.Skip(days.Count - 3).ToList();
        double a = first.Average(d => d.T), b = last.Average(d => d.T), diff = b - a;
        string when = $"em {first[0].Day:dd/MM}–{first[^1].Day:dd/MM}";
        if (diff >= 5)
            return $"{name}: {diff:0} °C a mais em uso pesado do que {when} ({a:0} → {b:0} °C). Se o ambiente não esquentou tanto, " +
                   "costuma ser poeira nos filtros e dissipadores ou pasta térmica secando.";
        if (diff <= -5) return $"{name}: {-diff:0} °C a menos em uso pesado do que {when} ({a:0} → {b:0} °C).";
        return $"{name}: temperatura em uso pesado estável desde {first[0].Day:dd/MM} ({a:0} → {b:0} °C).";
    }

    private static double Median(IEnumerable<double> v)
    {
        var s = v.OrderBy(x => x).ToList();
        return s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2;
    }
}
