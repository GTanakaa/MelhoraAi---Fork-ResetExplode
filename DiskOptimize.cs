using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ResetExplode;

/// <summary>Um volume com letra e o que se sabe da otimização dele.</summary>
public sealed record OptVolume(string Letter, string Media, string Bus, string Disk, DateTime? LastOk, DateTime? LastFail, string FailText);

/// <summary>
/// "SSD otimizado": confere o TRIM e quando o Windows otimizou cada disco pela última vez, e otimiza com o otimizador do
/// próprio Windows: no SSD só o TRIM (defrag /L: avisa o SSD quais espaços estão livres; nunca desfragmenta),
/// no HD a otimização padrão (defrag /O: desfragmentação).
/// </summary>
public static class DiskOptimize
{
    public const int MaxDays = 30; // o Windows otimiza toda semana; um mês sem otimizar quer dizer que a tarefa não está rodando

    public static (List<OptVolume> Vols, bool TrimOn, bool? TaskOn) Read()
    {
        var media = MediaByLetter();
        var (ok, fail) = Events();
        var vols = new List<OptVolume>();
        foreach (var di in DriveInfo.GetDrives())
        {
            if (di.DriveType != DriveType.Fixed || !di.IsReady) continue;
            string l = di.Name[..1].ToUpperInvariant();
            var m = media.TryGetValue(l, out var x) ? x : ("", "", "");
            fail.TryGetValue(l, out var f);
            vols.Add(new OptVolume(l, m.Item1, m.Item2, m.Item3, ok.TryGetValue(l, out var o) ? o : null, f.When == default ? null : f.When, f.Text ?? ""));
        }
        return (vols, TrimOn(), TaskOn());
    }

    /// <summary>Letra → tipo (SSD, HDD ou vazio se o Windows não sabe), barramento e nome do disco físico.</summary>
    public static Dictionary<string, (string Media, string Bus, string Disk)> MediaByLetter()
    {
        var media = new Dictionary<string, (string Media, string Bus, string Disk)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
            scope.Connect();
            var disks = new Dictionary<string, (string, string, string)>();
            using (var s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT DeviceId, FriendlyName, MediaType, BusType FROM MSFT_PhysicalDisk")))
                foreach (ManagementObject d in s.Get())
                    disks[d["DeviceId"]?.ToString() ?? ""] = (
                        Convert.ToInt32(d["MediaType"] ?? 0) switch { 3 => "HDD", 4 => "SSD", _ => "" },
                        Convert.ToInt32(d["BusType"] ?? 0) switch { 17 => "NVMe", 11 => "SATA", 7 => "USB", 8 => "RAID", 15 => "Virtual", _ => "" },
                        d["FriendlyName"]?.ToString()?.Trim() ?? "");
            using (var s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT DriveLetter, DiskNumber FROM MSFT_Partition")))
                foreach (ManagementObject p in s.Get())
                    if (p["DriveLetter"] is char c && c != '\0' && disks.TryGetValue(p["DiskNumber"]?.ToString() ?? "", out var d))
                        media[c.ToString()] = d;
        }
        catch { }
        return media;
    }

    /// <summary>Últimas otimizações (evento 258) e falhas (264) do otimizador do Windows, por letra.</summary>
    private static (Dictionary<string, DateTime> Ok, Dictionary<string, (DateTime When, string Text)> Fail) Events()
    {
        var ok = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        var fail = new Dictionary<string, (DateTime, string)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var q = new EventLogQuery("Application", PathType.LogName,
                "*[System[Provider[@Name='Microsoft-Windows-Defrag'] and (EventID=258 or EventID=264)]]") { ReverseDirection = true };
            using var r = new EventLogReader(q);
            for (int n = 0; n < 1000 && r.ReadEvent() is { } e; n++)
                using (e)
                {
                    if (e.Properties.Count < 2 || e.TimeCreated is not DateTime t) continue;
                    if (VolumeLetter(e.Properties[1].Value?.ToString()) is not string l) continue;
                    if (e.Id == 258) ok.TryAdd(l, t);
                    else fail.TryAdd(l, (t, e.Properties.Count > 2 ? e.Properties[2].Value?.ToString() ?? "" : ""));
                }
        }
        catch { }
        return (ok, fail);
    }

    /// <summary>"KINGSTON-F (D:)" ou "(C:)" -> "D" / "C".</summary>
    internal static string? VolumeLetter(string? s) => s != null && Regex.Match(s, @"\(([A-Za-z]):\)") is { Success: true } m ? m.Groups[1].Value.ToUpperInvariant() : null;

    /// <summary>TRIM do NTFS: DisableDeleteNotification 0 (ou ausente, o padrão) = ligado.</summary>
    private static bool TrimOn()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\FileSystem");
            return k?.GetValue("DisableDeleteNotification") is not int v || v == 0;
        }
        catch { return true; }
    }

    private static dynamic? DefragTask()
    {
        var t = Type.GetTypeFromProgID("Schedule.Service");
        if (t == null) return null;
        dynamic svc = Activator.CreateInstance(t)!;
        svc.Connect();
        return svc.GetFolder(@"\Microsoft\Windows\Defrag").GetTask("ScheduledDefrag");
    }

    /// <summary>A otimização semanal do Windows está ligada? null = não deu para ler.</summary>
    private static bool? TaskOn()
    {
        try { return DefragTask() is { } task ? (bool)task.Enabled : null; } catch { return null; }
    }

    public static void EnableTask() { var t = DefragTask() ?? throw new InvalidOperationException("tarefa não encontrada"); t.Enabled = true; }

    public static void EnableTrim() => Run("fsutil.exe", "behavior set DisableDeleteNotify NTFS 0");

    /// <summary>SSD: só o TRIM (/L). HD: a otimização padrão do Windows (/O, desfragmenta). Tipo desconhecido não chega aqui.</summary>
    public static void Optimize(string letter, bool ssd) => Run("defrag.exe", ssd ? $"{letter}: /L" : $"{letter}: /O");

    private static void Run(string exe, string args)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe), args)
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi)!;
        var outTask = p.StandardOutput.ReadToEndAsync();
        string err = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0)
        {
            string o = (outTask.Result + "\n" + err).Trim();
            string last = o.Split('\n').Select(x => x.Trim()).LastOrDefault(x => x.Length > 0) ?? "";
            throw new InvalidOperationException(last.Length > 0 ? last : $"terminou com o código {p.ExitCode}");
        }
    }

    // ------------------------------------------------------------------ o que mostrar

    /// <summary>O aviso de cada unidade. Fix "opt:X" = botão OTIMIZAR (só SSD e HD internos identificados).</summary>
    public static CheckFinding Assess(OptVolume v, bool trimOn, DateTime now)
    {
        string name = $"{v.Letter}:" + (v.Disk.Length > 0 ? $" · {v.Disk}" : "");
        string kind = v.Media == "SSD" ? $"SSD {v.Bus}".Trim() : v.Media == "HDD" ? "HD" : "";
        if (v.Bus is "USB" or "RAID" or "Virtual" || kind.Length == 0)
            return new(null, $"{name}: o Windows cuida", v.Bus == "USB"
                ? "Disco USB. Muitos adaptadores USB não repassam o TRIM; o Windows otimiza quando é possível. Não oferecemos aqui."
                : "Tipo de disco não identificado (RAID, virtual ou adaptador). Por segurança, não oferecemos otimizar aqui.");

        int? days = v.LastOk is DateTime d ? Math.Max(0, (int)(now - d).TotalDays) : null;
        string when = days switch { null => "sem registro de otimização no histórico do Windows", 0 => "otimizado hoje", 1 => "otimizado ontem", _ => $"otimizado há {days} dias" };
        string fail = v.LastFail is DateTime f && (v.LastOk == null || f > v.LastOk)
            ? $" A última tentativa falhou ({f:dd/MM}): {v.FailText.Trim().TrimEnd('.')}." : "";
        bool late = days is null or > MaxDays;
        string what = v.Media == "SSD"
            ? "Aqui o app faz só o TRIM: avisa o SSD quais espaços estão livres, para ele manter a velocidade de gravação. Não desfragmenta e não gasta a vida útil."
            : "No HD o otimizar do Windows desfragmenta: junta os pedaços dos arquivos. Pode levar de minutos a mais de uma hora; dá para usar o PC enquanto isso.";
        if (v.Media == "SSD" && !trimOn)
            return new(false, $"{name}: TRIM desligado", $"{kind}. Com o TRIM desligado o SSD perde velocidade de gravação com o tempo. Ligue o TRIM (botão no fim da lista).");
        return late || fail.Length > 0
            ? new(false, $"{name}: {when}", $"{kind}.{fail} {what}") { FixLabel = "OTIMIZAR", Fix = "opt:" + v.Letter }
            : new(true, $"{name}: {when}", $"{kind}. O Windows está otimizando sozinho, como deve.") { FixLabel = "OTIMIZAR AGORA", Fix = "opt:" + v.Letter };
    }

    public static List<CheckFinding> Findings(List<OptVolume> vols, bool trimOn, bool? taskOn, DateTime now)
    {
        var list = vols.OrderBy(v => v.Letter).Select(v => Assess(v, trimOn, now)).ToList();
        bool anySsd = vols.Any(v => v.Media == "SSD");
        if (anySsd && !trimOn)
            list.Add(new(false, "TRIM desligado no Windows", "O padrão do Windows é ligado. Ligar é seguro em qualquer SSD; em HD não faz nada.") { FixLabel = "LIGAR TRIM", Fix = "trim" });
        if (taskOn == false)
            list.Add(new(false, "Otimização semanal do Windows desligada", "O Windows otimiza os discos sozinho uma vez por semana, com o PC parado. Ela está desligada; ligue para não depender de lembrar.")
                     { FixLabel = "LIGAR", Fix = "task" });
        return list.OrderBy(x => x.Ok switch { false => 0, null => 1, true => 2 }).ToList();
    }
}
