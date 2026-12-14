namespace ResetExplode;

/// <summary>Modo da Otimização de Entrega, quem definiu (DefaultProvider = a própria pessoa) e o envio deste mês.</summary>
public sealed record DoState(string Mode, string Provider, long UpInternet, long UpLan);

/// <summary>
/// "Otimização de Entrega" do Windows Update: com "PCs na internet", o Windows usa o upload da conexão para enviar
/// atualizações a outros PCs, o que pode subir o ping. Usa os comandos oficiais (Get-DOConfig / Set-DODownloadMode),
/// os mesmos três modos da tela Configurações → Windows Update → Opções avançadas → Otimização de Entrega.
/// </summary>
public static class DeliveryOpt
{
    public static readonly string[] Modes = ["CdnOnly", "Lan", "Internet"];

    public static async Task<DoState?> ReadAsync()
    {
        var (code, output) = await PowerShellRunner.RunAsync(
            "$c = Get-DOConfig; $s = try { Get-DeliveryOptimizationPerfSnapThisMonth } catch { $null }; " +
            "'DO|' + $c.DownloadMode + '|' + $c.DownloadModeProvider + '|' + $s.UploadInternetBytes + '|' + $s.UploadLanBytes");
        return code == 0 ? Parse(output) : null;
    }

    internal static DoState? Parse(string output)
    {
        var p = output.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("DO|"))?.Split('|');
        if (p is not { Length: 5 } || p[1].Length == 0) return null;
        return new(p[1], p[2], long.TryParse(p[3], out var i) ? i : 0, long.TryParse(p[4], out var l) ? l : 0);
    }

    /// <summary>Troca o modo. null = feito; senão, o motivo.</summary>
    public static async Task<string?> SetAsync(string mode)
    {
        if (!Modes.Contains(mode)) return "modo desconhecido";
        var (code, output) = await PowerShellRunner.RunAsync($"Set-DODownloadMode -DownloadMode {mode}");
        if (code == 0) return null;
        string first = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";
        return first.Length > 0 ? first : $"código {code}";
    }

    internal static string Name(string mode) => mode switch
    {
        "CdnOnly" => "desligado (baixa só da Microsoft)",
        "Lan" => "só PCs da rede local",
        "Internet" => "PCs na internet e na rede local",
        _ => mode,
    };

    /// <summary>Texto do card e se vale trocar para "só rede local".</summary>
    internal static (bool Offer, string Text) Assess(DoState s)
    {
        string up = s.UpInternet >= 1L << 30 ? $"{s.UpInternet / 1073741824.0:0.0} GB" : $"{s.UpInternet / 1048576.0:0} MB";
        if (!s.Provider.Equals("DefaultProvider", StringComparison.OrdinalIgnoreCase))
            return (false, $"Modo: {Name(s.Mode)}. Definido por uma política (empresa ou escola), por isso o app não muda.");
        return s.Mode switch
        {
            "Internet" => (true, $"Modo: {Name(s.Mode)}. O Windows pode usar o upload da sua internet para enviar atualizações a outros PCs, " +
                                 $"o que pode subir o ping em jogos e chamadas. Este mês enviou {up} para PCs na internet. " +
                                 "Em \"só rede local\" ele compartilha apenas com os PCs da sua casa, e as atualizações continuam baixando normalmente."),
            "Lan" => (false, $"Modo: {Name(s.Mode)}. O Windows não usa o upload da internet para isso: está certo."),
            "CdnOnly" => (false, $"Modo: {Name(s.Mode)}. O Windows não envia atualizações para outros PCs: está certo."),
            _ => (false, $"Modo: {s.Mode}."),
        };
    }
}
