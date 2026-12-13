using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Win32;

namespace ResetExplode;

public sealed record DnsProvider(string Name, string[] V4, string[] V6);

/// <summary>Resultado de um DNS: tempo típico de resposta (mediana) e quantas consultas ficaram sem resposta.</summary>
public sealed class DnsResult
{
    public string Name { get; init; } = "";
    public string Servers { get; init; } = "";
    public double? MedianMs { get; init; }
    public int Failed { get; init; }
    public int Total { get; init; }
    public bool Current { get; init; }
    public DnsProvider? Provider { get; init; }    // null = o DNS atual (roteador ou provedor de internet)
    public bool CanUse => Provider != null && !Current;
    public string MsText => MedianMs is double m ? $"{m:0} ms" : "sem resposta";
    public string Note => (Current ? "EM USO" : "") + (Failed > 0 && MedianMs != null ? $"{(Current ? " · " : "")}{Failed} de {Total} sem resposta" : "");
}

/// <summary>Configuração de DNS de uma conexão, para voltar ao original (null = automático, vindo do roteador).</summary>
public sealed class DnsBackup
{
    public string AdapterId { get; set; } = "";
    public List<string>? V4 { get; set; }
    public List<string>? V6 { get; set; }
}

/// <summary>"DNS mais rápido": mede os DNS públicos e o atual a partir desta conexão e troca (com volta ao original).</summary>
public static class DnsSpeed
{
    public static readonly DnsProvider[] Providers =
    {
        new("Cloudflare", new[] { "1.1.1.1", "1.0.0.1" }, new[] { "2606:4700:4700::1111", "2606:4700:4700::1001" }),
        new("Google", new[] { "8.8.8.8", "8.8.4.4" }, new[] { "2001:4860:4860::8888", "2001:4860:4860::8844" }),
        new("Quad9", new[] { "9.9.9.9", "149.112.112.112" }, new[] { "2620:fe::fe", "2620:fe::9" }),
        new("OpenDNS", new[] { "208.67.222.222", "208.67.220.220" }, new[] { "2620:119:35::35", "2620:119:53::53" }),
    };

    // sites que quase todo mundo abre: o tempo medido é o do dia a dia (o DNS já tem a resposta guardada)
    private static readonly string[] Domains = { "google.com", "youtube.com", "whatsapp.net", "discord.com", "steampowered.com", "epicgames.com", "netflix.com", "uol.com.br" };

    /// <summary>Mede o DNS atual e os públicos, todos ao mesmo tempo. Leva uns 3 s.</summary>
    public static async Task<List<DnsResult>> MeasureAsync(NetworkInterface nic, CancellationToken ct)
    {
        var current = nic.GetIPProperties().DnsAddresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork).Select(a => a.ToString()).ToList();
        var jobs = new List<Task<DnsResult>>();
        var mine = Providers.FirstOrDefault(p => current.Count > 0 && p.V4.Contains(current[0]));
        if (current.Count > 0 && mine == null)
            jobs.Add(One("Atual (roteador ou provedor de internet)", current[0], string.Join(", ", current), true, null, ct));
        foreach (var p in Providers)
            jobs.Add(One(p.Name, p.V4[0], string.Join(", ", p.V4), p == mine, p, ct));
        var all = await Task.WhenAll(jobs);
        return all.OrderBy(r => r.MedianMs ?? double.MaxValue).ToList();
    }

    private static async Task<DnsResult> One(string name, string server, string servers, bool current, DnsProvider? p, CancellationToken ct)
    {
        var ms = new List<double>(); int failed = 0, total = 0;
        for (int round = 0; round < 3; round++)
            foreach (var d in Domains)
            {
                total++;
                var t = await QueryMs(IPAddress.Parse(server), d, ct);
                if (t is double v) ms.Add(v); else failed++;
            }
        return new DnsResult { Name = name, Servers = servers, Current = current, Provider = p, Failed = failed, Total = total,
                               MedianMs = failed * 2 > total ? null : Median(ms) };
    }

    internal static double? Median(List<double> v)
    {
        if (v.Count == 0) return null;
        var s = v.OrderBy(x => x).ToList();
        return s.Count % 2 == 1 ? s[s.Count / 2] : (s[s.Count / 2 - 1] + s[s.Count / 2]) / 2;
    }

    /// <summary>Uma consulta (registro A) direto no servidor, por UDP. null = sem resposta em 1 s.</summary>
    private static async Task<double?> QueryMs(IPAddress server, string domain, CancellationToken ct)
    {
        using var udp = new UdpClient(server.AddressFamily);
        ushort id = (ushort)Random.Shared.Next(1, 65535);
        var packet = BuildQuery(id, domain);
        var sw = Stopwatch.StartNew();
        try
        {
            await udp.SendAsync(packet, new IPEndPoint(server, 53), ct);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(1000);
            while (true)
            {
                var r = await udp.ReceiveAsync(timeout.Token);
                if (r.Buffer.Length >= 12 && (r.Buffer[0] << 8 | r.Buffer[1]) == id) return sw.Elapsed.TotalMilliseconds;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
        catch (SocketException) { return null; }
    }

    internal static byte[] BuildQuery(ushort id, string domain)
    {
        var b = new List<byte> { (byte)(id >> 8), (byte)id, 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0 }; // pede recursão, 1 pergunta
        foreach (var label in domain.Split('.'))
        {
            b.Add((byte)label.Length);
            b.AddRange(System.Text.Encoding.ASCII.GetBytes(label));
        }
        b.AddRange(new byte[] { 0, 0, 1, 0, 1 }); // fim do nome, tipo A, classe IN
        return b.ToArray();
    }

    /// <summary>Vale trocar? Só se o melhor público for claramente mais rápido que o atual (10 ms e 20% a menos), ou se o atual falha.</summary>
    public static DnsResult? Recommend(List<DnsResult> results)
    {
        var cur = results.FirstOrDefault(r => r.Current);
        var best = results.Where(r => r.Provider != null && r.MedianMs != null && r.Failed * 10 <= r.Total).MinBy(r => r.MedianMs);
        if (best == null || best.Current) return null;
        if (cur?.MedianMs is not double c) return best; // atual não responde
        if (cur.Failed * 5 > cur.Total) return best;     // atual perde mais de 20% das consultas
        return best.MedianMs <= c - 10 && best.MedianMs <= c * 0.8 ? best : null;
    }

    public static string Summary(List<DnsResult> results, DnsResult? pick)
    {
        var cur = results.FirstOrDefault(r => r.Current);
        if (pick != null)
            return $"{pick.Name} responde em {pick.MsText}" + (cur != null ? $", contra {cur.MsText} do DNS que você usa hoje." : ".") +
                   " Trocar deixa mais rápido abrir sites, lojas e entrar em partidas (não muda o ping dentro do jogo).";
        return cur != null ? $"O DNS que você usa hoje ({cur.Provider?.Name ?? "do roteador ou do provedor"}, {cur.MsText}) já está entre os mais rápidos: não vale trocar."
                           : "Não deu para medir o DNS atual.";
    }

    // ---------------- trocar e voltar ----------------

    public static DnsBackup ReadConfig(NetworkInterface nic)
    {
        static List<string>? Read(string root, string id)
        {
            using var k = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{root}\Parameters\Interfaces\{id}");
            string s = k?.GetValue("NameServer") as string ?? "";
            var list = s.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            return list.Count == 0 ? null : list; // vazio = automático
        }
        return new DnsBackup { AdapterId = nic.Id, V4 = Read("Tcpip", nic.Id), V6 = Read("Tcpip6", nic.Id) };
    }

    /// <summary>Usa o provedor nesta conexão. Com IPv6 de verdade usa também o IPv6 dele; sem, deixa o IPv6 sem DNS (senão o Windows continuaria perguntando ao roteador).</summary>
    public static void Apply(NetworkInterface nic, DnsProvider p)
    {
        int idx = nic.GetIPProperties().GetIPv4Properties().Index;
        Set("ipv4", idx, p.V4);
        bool v6 = nic.GetIPProperties().UnicastAddresses.Any(u => u.Address.AddressFamily == AddressFamily.InterNetworkV6 &&
                                                                    !u.Address.IsIPv6LinkLocal && !u.Address.IsIPv6SiteLocal &&
                                                                    (u.Address.GetAddressBytes()[0] & 0xE0) == 0x20); // 2000::/3, endereço de internet
        try { Set("ipv6", nic.GetIPProperties().GetIPv6Properties().Index, v6 ? p.V6 : new[] { "none" }); } catch { }
        Flush();
    }

    public static void Restore(NetworkInterface nic, DnsBackup b)
    {
        Set("ipv4", nic.GetIPProperties().GetIPv4Properties().Index, b.V4?.ToArray());
        try { Set("ipv6", nic.GetIPProperties().GetIPv6Properties().Index, b.V6?.ToArray()); } catch { }
        Flush();
    }

    /// <summary>null = automático (DHCP). { "none" } = nenhum.</summary>
    private static void Set(string fam, int idx, string[]? servers)
    {
        if (servers == null) { Netsh($"interface {fam} set dnsservers name={idx} source=dhcp"); return; }
        Netsh($"interface {fam} set dnsservers name={idx} source=static address={servers[0]} register=primary validate=no");
        for (int i = 1; i < servers.Length; i++) Netsh($"interface {fam} add dnsservers name={idx} address={servers[i]} index={i + 1} validate=no");
    }

    private static void Netsh(string args)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe"), args)
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi)!;
        string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit(10000);
        if (p.ExitCode != 0) throw new InvalidOperationException(o.Trim().Length > 0 ? o.Trim() : $"netsh terminou com {p.ExitCode}");
    }

    private static void Flush()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "ipconfig.exe"), "/flushdns")
                                        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
            p.WaitForExit(5000);
        }
        catch { }
    }
}
