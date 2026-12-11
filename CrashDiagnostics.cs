using System.Diagnostics.Eventing.Reader;
using System.IO;
using Microsoft.Win32;

namespace ResetExplode;

/// <summary>Um desligamento inesperado (Kernel-Power 41) com o que dá para saber sobre ele.</summary>
public sealed record CrashEvent(DateTime Boot, DateTime? LastSeen, string Title, string Detail)
{
    public string When => LastSeen is { } t ? $"{t:dd/MM/yyyy HH:mm}" : $"{Boot:dd/MM/yyyy HH:mm} (religou)";
}

public sealed record CrashReport(List<CrashEvent> Events, int Dumps, bool DumpsEnabled, HardwareErrors Hw, string Verdict, string? Error);

/// <summary>Aba MELHORA FERRAMENTAS · Quedas: por que o PC desligou ou reiniciou sozinho. Só lê, não altera nada.</summary>
public static class CrashDiagnostics
{
    private const string MinidumpDir = @"C:\Windows\Minidump";

    public static CrashReport Analyze(int days = 30)
    {
        var since = DateTime.Now.AddDays(-days);
        var hw = OcCheck.ErrorsSince(since);
        int dumps = 0;
        try { if (Directory.Exists(MinidumpDir)) dumps = Directory.GetFiles(MinidumpDir, "*.dmp").Count(f => File.GetLastWriteTime(f) >= since); } catch { }
        bool dumpsOn = (Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\CrashControl")?.GetValue("CrashDumpEnabled") as int? ?? 1) != 0;

        List<CrashEvent> events;
        try { events = ReadCrashes(since); }
        catch (Exception ex) { return new CrashReport([], dumps, dumpsOn, hw, "", ex.Message); }

        return new CrashReport(events, dumps, dumpsOn, hw, Verdict(events, dumps, dumpsOn, hw), null);
    }

    /// <summary>Só os desligamentos inesperados desde uma data (para os alertas em segundo plano). Pode lançar exceção.</summary>
    public static List<CrashEvent> CrashesSince(DateTime since) => ReadCrashes(since);

    private static List<CrashEvent> ReadCrashes(DateTime since)
    {
        string t = since.ToUniversalTime().ToString("o");
        // 6008 guarda o horário real da queda (último "sinal de vida" do Windows); é gravado no boot seguinte.
        var lastSeen = new List<(DateTime Logged, DateTime Crash)>();
        foreach (var r in Read($"*[System[EventID=6008 and TimeCreated[@SystemTime>='{t}']]]"))
            if (r.TimeCreated is { } logged && CrashTimeOf(r) is { } crash) lastSeen.Add((logged, crash));

        var list = new List<CrashEvent>();
        foreach (var r in Read($"*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41 and TimeCreated[@SystemTime>='{t}']]]"))
        {
            if (r.TimeCreated is not { } boot) continue;
            var d = Data(r);
            DateTime? seen = lastSeen.Where(x => Math.Abs((x.Logged - boot).TotalMinutes) < 5)
                                     .Select(x => (DateTime?)x.Crash).FirstOrDefault();
            list.Add(Classify(boot, seen, d));
        }
        return list;
    }

    internal static CrashEvent Classify(DateTime boot, DateTime? seen, IReadOnlyDictionary<string, string> d)
    {
        long bug = long.TryParse(d.GetValueOrDefault("BugcheckCode"), out var b) ? b : 0;
        bool longPress = d.GetValueOrDefault("LongPowerButtonPressDetected")?.Equals("true", StringComparison.OrdinalIgnoreCase) == true;
        bool sleep = d.GetValueOrDefault("SleepInProgress") is { } s && s != "0" && s.Length > 0;
        string off = seen is { } c ? Duration(boot - c) : "";

        if (bug != 0)
            return new(boot, seen, $"Tela azul (código 0x{bug:X})", "O Windows travou com erro. Pesquise o código ou veja o arquivo em C:\\Windows\\Minidump.");
        if (longPress)
            return new(boot, seen, "Desligado segurando o botão", "Alguém segurou o botão de ligar, geralmente porque o PC tinha travado.");
        if (sleep)
            return new(boot, seen, "Falha na suspensão", "Caiu enquanto entrava ou saía do modo de suspensão. Costuma ser driver ou BIOS.");
        if (seen is { } crash && (boot - crash).TotalMinutes >= 10)
            return new(boot, seen, "Energia cortada ou travamento", $"Ficou {off} fora do ar até ligar de novo. Se faltou luz nesse horário, foi isso.");
        return new(boot, seen, "Reinício brusco", (off.Length > 0 ? $"Religou em {off}. " : "") +
                   "Sem tela azul: oscilação de energia, botão de reset, fonte ou travamento total.");
    }

    internal static string Verdict(List<CrashEvent> ev, int dumps, bool dumpsOn, HardwareErrors hw)
    {
        if (ev.Count == 0) return "Nenhum desligamento inesperado no período. Tudo certo.";
        int blue = ev.Count(e => e.Title.StartsWith("Tela azul"));
        int power = ev.Count(e => e.Title.StartsWith("Energia") || e.Title.StartsWith("Reinício"));
        var parts = new List<string> { $"{ev.Count} desligamentos inesperados." };
        if (blue > 0) parts.Add($"{blue} foram tela azul: o problema é de software, driver ou hardware instável (RAM, overclock).");
        if (power > 0 && blue == 0 && hw.Total == 0)
            parts.Add("Nenhum deixou tela azul nem erro de hardware: o PC perdeu energia de uma vez ou congelou por completo. " +
                      "Se houve quedas de luz, essa é a causa (um nobreak resolve). Se não, suspeite da fonte, da RAM ou de travamento com o PC parado.");
        if (hw.Whea > 0) parts.Add($"{hw.Whea} erros de hardware (WHEA): CPU, RAM ou PCIe instáveis. Desfaça overclock/XMP e teste a RAM.");
        if (hw.GpuResets > 0) parts.Add($"{hw.GpuResets} reinícios do driver de vídeo.");
        if (!dumpsOn) parts.Add("Atenção: o Windows está configurado para não salvar telas azuis, então elas não deixam rastro.");
        else if (dumps > 0) parts.Add($"{dumps} arquivos de tela azul em C:\\Windows\\Minidump.");
        return string.Join(" ", parts);
    }

    internal static string Duration(TimeSpan s) =>
        s.TotalMinutes < 1 ? "menos de 1 min" :
        s.TotalHours < 1 ? $"{(int)s.TotalMinutes} min" :
        s.TotalDays < 1 ? $"{(int)s.TotalHours}h{s.Minutes:00}" : $"{(int)s.TotalDays}d {s.Hours}h";

    /// <summary>O 6008 traz um binário com dois SYSTEMTIME: local (0) e UTC (16). Usa o UTC, que não depende do idioma do Windows.</summary>
    internal static DateTime? CrashTimeOf(EventRecord r)
    {
        try { return r.Properties.Count > 7 && r.Properties[7].Value is byte[] raw ? FromSystemTime(raw, 16)?.ToLocalTime() : null; }
        catch { return null; }
    }

    internal static DateTime? FromSystemTime(byte[] raw, int offset)
    {
        if (raw.Length < offset + 16) return null;
        int W(int i) => BitConverter.ToUInt16(raw, offset + 2 * i);
        try { return new DateTime(W(0), W(1), W(3), W(4), W(5), W(6), DateTimeKind.Utc); }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    private static Dictionary<string, string> Data(EventRecord r)
    {
        var d = new Dictionary<string, string>();
        try
        {
            var x = System.Xml.Linq.XElement.Parse(r.ToXml());
            foreach (var e in x.Descendants().Where(e => e.Name.LocalName == "Data"))
                if (e.Attribute("Name")?.Value is { } n) d[n] = e.Value;
        }
        catch { }
        return d;
    }

    private static IEnumerable<EventRecord> Read(string xpath)
    {
        using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, xpath) { ReverseDirection = true });
        for (EventRecord? rec = reader.ReadEvent(); rec != null; rec = reader.ReadEvent())
            using (rec) yield return rec;
    }
}
