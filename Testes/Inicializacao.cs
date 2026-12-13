using System.Diagnostics;
using System.IO;
using ResetExplode;

namespace Testes;

internal static class Inicializacao
{
    public static void Run()
    {
        string X(params (string k, string v)[] d) => "<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><EventID>1</EventID></System><EventData>"
            + string.Concat(d.Select(x => $"<Data Name='{x.k}'>{x.v}</Data>")) + "</EventData></Event>";
        var p = BootPerf.Parse(X(("BootTime", "41367"), ("MainPathBootTime", "16967"), ("BootPostBootTime", "24400")))!;
        T.Assert(p["BootTime"] == "41367" && BootPerf.Parse("<<lixo") == null);
        var t = new DateTime(2026, 12, 10, 8, 0, 0);
        BootEvent E(int id, int day, params (string, string)[] d) => new(id, t.AddDays(day), BootPerf.Parse(X(d))!);
        var ev = new List<BootEvent>
        {
            E(100, 0, ("BootTime", "41367"), ("MainPathBootTime", "16967"), ("BootPostBootTime", "24400")),
            E(100, 1, ("BootTime", "30000"), ("MainPathBootTime", "15000"), ("BootPostBootTime", "15000")),
            E(100, 2, ("BootTime", "0")),                                           // sem tempo: ignora
            E(101, 0, ("Name", "OneDrive.exe"), ("FriendlyName", "Microsoft OneDrive"), ("TotalTime", "9000"), ("DegradationTime", "4000")),
            E(101, 1, ("Name", "onedrive.exe"), ("FriendlyName", "Microsoft OneDrive"), ("TotalTime", "8000"), ("DegradationTime", "2000")),
            E(101, 1, ("Name", @"C:\Program Files\X\a.exe"), ("FriendlyName", ""), ("TotalTime", "800"), ("DegradationTime", "500")),
            E(103, 1, ("Name", "WSearch"), ("FriendlyName", "Windows Search"), ("TotalTime", "3000"), ("DegradationTime", "1500")),
            E(102, 1, ("Name", "nvlddmkm.sys"), ("FriendlyName", "NVIDIA"), ("DegradationTime", "0")),   // sem atraso: ignora
        };
        var boots = BootPerf.Boots(ev);
        T.Assert(boots.Count == 2 && boots[0].BootMs == 30000);
        var slow = BootPerf.Slow(ev);
        T.Assert(slow.Count == 3 && slow[0].Name == "OneDrive.exe" && slow[0].Count == 2 && slow[0].AvgDegradeMs == 3000 && slow[0].Last == t.AddDays(1), slow[0].ToString());
        T.Assert(slow[0].Title == "Microsoft OneDrive (OneDrive.exe)" && slow[0].Text.StartsWith("+3,0 s a mais que o normal, em 2"), slow[0].Text);
        T.Assert(slow.Any(s => s.Kind == "serviço" && s.Name == "WSearch") && slow.Any(s => s.Name == "a.exe" && s.Title == "a.exe"));
        // Ligar ao item da inicialização pelo nome do .exe, sem casar pedaços de nomes
        T.Assert(BootPerf.Match("\"C:\\Users\\u\\AppData\\Local\\Microsoft\\OneDrive\\OneDrive.exe\" /background", slow)?.Name == "OneDrive.exe");
        T.Assert(BootPerf.Match(@"C:\Tools\xa.exe /min", slow) == null, "xa.exe não é a.exe");
        T.Assert(BootPerf.Match(@"""C:\Program Files\X\a.exe""", slow)?.Name == "a.exe");
        T.Assert(BootPerf.Match("WSearch", slow) == null, "serviço não casa com programa");
        var sum = BootPerf.Summary(boots);
        T.Assert(sum.Count == 1 && sum[0].Contains("30 s no total · 15 s até a área de trabalho"), sum[0]);
        T.Assert(BootPerf.Summary(new()).Single().StartsWith("O Windows ainda não registrou"));
        var many = Enumerable.Range(0, 6).Select(i => new BootRecord(t.AddDays(-i), 60000, 20000, 40000)).ToList();
        var s2 = BootPerf.Summary(many);
        T.Assert(s2.Count == 3 && s2[1].StartsWith("Média das últimas 5: 60 s") && s2[2].Contains("mais de 30 s"));
    }
}
