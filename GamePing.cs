using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Text.Json;

namespace ResetExplode;

public sealed record GamePingRow(string Region, string Address, double Avg, double Jitter, double LossPct, bool Answered)
{
    public string PingText => Answered ? $"{Avg:0} ms" : "sem resposta";
    public string Detail => Answered ? $"variação {Jitter:0} ms · perda {LossPct:0.#}%" : "o servidor não respondeu ao ping";
    public string Quality => !Answered ? "" : LossPct > 2 ? "INSTÁVEL" : Avg < 40 ? "ÓTIMO" : Avg < 80 ? "BOM" : Avg < 130 ? "JOGÁVEL" : "ALTO";
}

public sealed record GamePingGroup(string Title, string Summary, List<GamePingRow> Rows);

/// <summary>
/// Ping até os servidores de jogos, por região. Valve: lista oficial de relays (a mesma que o Steam usa), baixada na hora.
/// Epic: endereços de ping que o próprio Fortnite usa. Só envia ping e uma consulta de leitura à Steam: nada do PC sai daqui.
/// </summary>
public static class GamePing
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private const int Count = 15, IntervalMs = 200;

    private static readonly (string Code, string Name)[] Epic =
    {
        ("br", "Brasil"), ("nae", "América do Norte · Leste"), ("nac", "América do Norte · Centro"), ("naw", "América do Norte · Oeste"),
        ("eu", "Europa"), ("me", "Oriente Médio"), ("asia", "Ásia"), ("oce", "Oceania"),
    };

    /// <summary>Lê a lista de relays da Valve: região → primeiro IPv4 válido. Ignora o que não entender.</summary>
    public static List<(string Name, IPAddress Ip)> ParseValve(string json)
    {
        var list = new List<(string, IPAddress)>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("pops", out var pops) || pops.ValueKind != JsonValueKind.Object) return list;
        foreach (var pop in pops.EnumerateObject())
        {
            if (pop.Value.ValueKind != JsonValueKind.Object || !pop.Value.TryGetProperty("relays", out var relays) || relays.ValueKind != JsonValueKind.Array) continue;
            string name = pop.Value.TryGetProperty("desc", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString()! : pop.Name;
            foreach (var r in relays.EnumerateArray())
                if (r.ValueKind == JsonValueKind.Object && r.TryGetProperty("ipv4", out var v) && v.ValueKind == JsonValueKind.String
                    && IPAddress.TryParse(v.GetString(), out var ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                { list.Add((name, ip)); break; }
        }
        return list;
    }

    private static async Task<GamePingRow> Measure(string region, IPAddress ip, CancellationToken ct)
    {
        var rtts = new List<double>();
        using var p = new Ping();
        int sent = 0;
        for (int i = 0; i < Count && !ct.IsCancellationRequested; i++)
        {
            if (i == 3 && rtts.Count == 0) break; // não responde: não fica esperando as 15 tentativas
            sent++;
            var start = Environment.TickCount64;
            try
            {
                var r = await p.SendPingAsync(ip, 1500);
                if (r.Status == IPStatus.Success) rtts.Add(Math.Max(1, r.RoundtripTime));
            }
            catch (PingException) { }
            int wait = IntervalMs - (int)(Environment.TickCount64 - start);
            if (wait > 0) await Task.Delay(wait, ct);
        }
        ct.ThrowIfCancellationRequested();
        return Row(region, ip.ToString(), rtts, sent);
    }

    public static GamePingRow Row(string region, string address, List<double> rtts, int sent)
    {
        if (rtts.Count == 0) return new(region, address, 0, 0, 100, false);
        double jit = 0;
        for (int i = 1; i < rtts.Count; i++) jit += Math.Abs(rtts[i] - rtts[i - 1]);
        jit = rtts.Count > 1 ? jit / (rtts.Count - 1) : 0;
        return new(region, address, rtts.Average(), jit, 100.0 * (sent - rtts.Count) / sent, true);
    }

    /// <summary>Melhores primeiro (sem perda e menor ping); os que não respondem vão para o fim.</summary>
    public static List<GamePingRow> Sort(IEnumerable<GamePingRow> rows) =>
        rows.OrderBy(r => !r.Answered).ThenBy(r => r.LossPct > 2).ThenBy(r => r.Avg).ToList();

    public static string Summarize(List<GamePingRow> sorted)
    {
        var best = sorted.FirstOrDefault(r => r.Answered);
        if (best == null) return "Nenhum servidor respondeu: sem internet ou ping bloqueado pela rede.";
        string s = $"Melhor para você: {best.Region}, {best.Avg:0} ms";
        if (best.LossPct > 2) s += $" (com {best.LossPct:0.#}% de perda: veja o teste de rede acima)";
        else if (best.Jitter > 20) s += $" (a variação de {best.Jitter:0} ms pode causar engasgos)";
        return s + ".";
    }

    public static async Task<List<GamePingGroup>> Run(Action<string> progress, CancellationToken ct)
    {
        progress("Baixando a lista de servidores da Valve…");
        List<(string Name, IPAddress Ip)> valve = new();
        string? valveErr = null;
        try { valve = ParseValve(await Http.GetStringAsync("https://api.steampowered.com/ISteamApps/GetSDRConfig/v1/?appid=730", ct)); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { valveErr = "Não foi possível baixar a lista de servidores da Valve agora."; }

        var epicIps = await Task.WhenAll(Epic.Select(async e =>
        {
            try
            {
                var a = await Dns.GetHostAddressesAsync($"ping-{e.Code}.ds.on.epicgames.com", System.Net.Sockets.AddressFamily.InterNetwork, ct);
                return a.Length > 0 ? (e.Name, Ip: a[0]) : (e.Name, Ip: (IPAddress?)null);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch { return (e.Name, Ip: (IPAddress?)null); }
        }));

        progress($"Medindo o ping até {valve.Count + epicIps.Length} regiões (≈ 10 s)…");
        var valveTask = Task.WhenAll(valve.Select(v => Measure(v.Name, v.Ip, ct)));
        var epicTask = Task.WhenAll(epicIps.Select(e => e.Ip is IPAddress ip ? Measure(e.Name, ip, ct)
                                                                              : Task.FromResult(new GamePingRow(e.Name, "", 0, 0, 100, false))));
        var valveRows = Sort(await valveTask);
        var epicRows = Sort(await epicTask);

        var groups = new List<GamePingGroup>();
        groups.Add(valveErr != null || valveRows.Count == 0
            ? new("Counter-Strike 2 · Dota 2 · Deadlock (Valve)", valveErr ?? "A Valve não devolveu nenhum servidor.", new())
            : new("Counter-Strike 2 · Dota 2 · Deadlock (Valve)", Summarize(valveRows), valveRows.Where(r => r.Answered).Take(6).ToList()));
        groups.Add(new("Fortnite (Epic)", Summarize(epicRows), epicRows));
        return groups;
    }
}
