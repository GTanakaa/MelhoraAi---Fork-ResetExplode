using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Xml.Linq;

namespace ResetExplode;

public sealed record BootRecord(DateTime At, int BootMs, int MainMs, int PostMs);

/// <summary>Algo que o Windows registrou como "demorou mais que o normal" numa inicialização.</summary>
public sealed record SlowItem(string Kind, string Name, string Friendly, int Count, int AvgDegradeMs, DateTime Last)
{
    public string Title => Friendly.Length > 0 && !Friendly.Equals(Name, StringComparison.OrdinalIgnoreCase) ? $"{Friendly} ({Name})" : Name;
    public string Text => $"+{AvgDegradeMs / 1000.0:0.0} s a mais que o normal, em {Count} inicialização(ões) · última em {Last:dd/MM}";
}

public sealed record BootEvent(int Id, DateTime At, Dictionary<string, string> Data);

/// <summary>
/// Desempenho da inicialização, do registro que o próprio Windows grava (Diagnostics-Performance):
/// 100 = tempo de cada inicialização; 101/102/103 = programa, driver ou serviço que demorou mais que o normal.
/// Só lê; precisa de administrador (o app já roda assim).
/// </summary>
public static class BootPerf
{
    private const string Log = "Microsoft-Windows-Diagnostics-Performance/Operational";

    public static List<BootEvent> ReadEvents(int days)
    {
        var list = new List<BootEvent>();
        long ms = (long)days * 86_400_000;
        var q = new EventLogQuery(Log, PathType.LogName,
            $"*[System[(EventID=100 or EventID=101 or EventID=102 or EventID=103) and TimeCreated[timediff(@SystemTime) <= {ms}]]]");
        using var reader = new EventLogReader(q);
        for (EventRecord? r = reader.ReadEvent(); r != null; r = reader.ReadEvent())
            using (r)
                if (r.TimeCreated is DateTime at && Parse(r.ToXml()) is { } data)
                    list.Add(new BootEvent(r.Id, at, data));
        return list;
    }

    /// <summary>Campos &lt;Data Name="..."&gt; do evento.</summary>
    public static Dictionary<string, string>? Parse(string xml)
    {
        try
        {
            var doc = XDocument.Parse(xml);
            return doc.Descendants().Where(e => e.Name.LocalName == "Data" && e.Attribute("Name") != null)
                      .GroupBy(e => e.Attribute("Name")!.Value)
                      .ToDictionary(g => g.Key, g => g.First().Value.Trim());
        }
        catch { return null; }
    }

    private static int Int(Dictionary<string, string> d, string k) => d.TryGetValue(k, out var v) && int.TryParse(v, out int i) ? i : 0;

    public static List<BootRecord> Boots(IEnumerable<BootEvent> events) =>
        events.Where(e => e.Id == 100 && Int(e.Data, "BootTime") > 0)
              .Select(e => new BootRecord(e.At, Int(e.Data, "BootTime"), Int(e.Data, "MainPathBootTime"), Int(e.Data, "BootPostBootTime")))
              .OrderByDescending(b => b.At).ToList();

    /// <summary>Junta por nome (o mesmo programa em várias inicializações), os que mais atrasam primeiro.</summary>
    public static List<SlowItem> Slow(IEnumerable<BootEvent> events) =>
        events.Where(e => e.Id is 101 or 102 or 103 && Int(e.Data, "DegradationTime") > 0)
              .Select(e =>
              {
                  string name = e.Data.GetValueOrDefault("Name", "");
                  string friendly = e.Data.GetValueOrDefault("FriendlyName", "");
                  if (name.Length == 0) name = friendly;
                  return (Kind: e.Id switch { 101 => "programa", 102 => "driver", _ => "serviço" }, Name: Path.GetFileName(name), Friendly: friendly, e.At,
                          Ms: Int(e.Data, "DegradationTime"));
              })
              .Where(x => x.Name.Length > 0)
              .GroupBy(x => (x.Kind, Key: x.Name.ToLowerInvariant()))
              .Select(g => new SlowItem(g.Key.Kind, g.First().Name, g.OrderByDescending(x => x.At).First().Friendly, g.Count(),
                                        (int)g.Average(x => x.Ms), g.Max(x => x.At)))
              .OrderByDescending(s => (long)s.AvgDegradeMs * s.Count).ToList();

    public static string Seconds(int ms) => $"{ms / 1000.0:0.#} s";

    public static List<string> Summary(List<BootRecord> boots)
    {
        if (boots.Count == 0)
            return new() { "O Windows ainda não registrou nenhuma inicialização completa. Com a Inicialização rápida ligada, só reiniciar (não desligar) conta." };
        var last = boots[0];
        var lines = new List<string>
        {
            $"Última ({last.At:dd/MM HH:mm}): {Seconds(last.BootMs)} no total · {Seconds(last.MainMs)} até a área de trabalho · " +
            $"mais {Seconds(last.PostMs)} até o PC ficar livre (programas da inicialização carregando)",
        };
        if (boots.Count >= 3)
        {
            var recent = boots.Take(5).ToList();
            lines.Add($"Média das últimas {recent.Count}: {Seconds((int)recent.Average(b => b.BootMs))} (área de trabalho em {Seconds((int)recent.Average(b => b.MainMs))}).");
        }
        if (last.PostMs > 30_000)
            lines.Add("Depois da área de trabalho o PC ainda leva mais de 30 s para ficar livre: é aí que pesam os programas da lista abaixo.");
        return lines;
    }

    /// <summary>O item da inicialização roda este arquivo? Compara pelo nome do .exe no comando.</summary>
    public static SlowItem? Match(string command, IEnumerable<SlowItem> slow) =>
        slow.FirstOrDefault(s => s.Kind == "programa" && s.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                                 && System.Text.RegularExpressions.Regex.IsMatch(command,
                                        @"(?:^|[\\/""\s])" + System.Text.RegularExpressions.Regex.Escape(s.Name) + @"(?:$|[""\s])",
                                        System.Text.RegularExpressions.RegexOptions.IgnoreCase)); // "a.exe" não casa com "xa.exe\"
}
