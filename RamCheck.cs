using System.Diagnostics.Eventing.Reader;
using System.Management;
using System.Text.RegularExpressions;

namespace ResetExplode;

/// <summary>Um pente de memória como o Windows informa (SMBIOS).</summary>
public sealed record RamModule(string Slot, string? Channel, string Maker, string Part, double Gb,
                               int MaxMhz, int Mhz, int MilliVolts, int Type)
{
    public string Title => $"{Slot}{(Channel != null ? $" · canal {Channel}" : "")} · {Gb:0} GB";
    public string Detail => $"{Maker} {Part}".Trim() + $" · {Mhz} MHz" + (MilliVolts > 0 ? $" · {MilliVolts / 1000.0:0.00} V" : "");
}

/// <summary>Resultado de uma verificação: Ok = true (certo), false (atenção) ou null (só informação).</summary>
public sealed record CheckFinding(bool? Ok, string Title, string Detail)
{
    public string Badge => Ok switch { true => "OK", false => "ATENÇÃO", null => "INFO" };
}

/// <summary>Aba RESET EXPLODE · Memória RAM: confere a configuração dos pentes. Só leitura.</summary>
public static class RamCheck
{
    private const int Ddr4 = 26, Ddr5 = 34;

    public static List<RamModule> Modules()
    {
        var list = new List<RamModule>();
        using var s = new ManagementObjectSearcher(
            "SELECT DeviceLocator, BankLabel, Manufacturer, PartNumber, Capacity, Speed, ConfiguredClockSpeed, ConfiguredVoltage, SMBIOSMemoryType FROM Win32_PhysicalMemory");
        foreach (ManagementObject mo in s.Get())
        {
            string Str(string n) => mo[n]?.ToString()?.Trim() ?? "";
            int Int(string n) => mo[n] is { } v ? Convert.ToInt32(v) : 0;
            string maker = Str("Manufacturer");
            if (maker.Equals("Unknown", StringComparison.OrdinalIgnoreCase)) maker = "";
            list.Add(new RamModule(Str("DeviceLocator"), ChannelOf(Str("BankLabel"), Str("DeviceLocator")), maker, Str("PartNumber"),
                                   Convert.ToUInt64(mo["Capacity"] ?? 0UL) / 1073741824.0,
                                   Int("Speed"), Int("ConfiguredClockSpeed"), Int("ConfiguredVoltage"), Int("SMBIOSMemoryType")));
        }
        return list;
    }

    /// <summary>"P0 CHANNEL A" (AMD) ou "ChannelA-DIMM0" (Intel) → "A". Null se a placa não informa.</summary>
    internal static string? ChannelOf(string bank, string locator)
    {
        foreach (var t in new[] { bank, locator })
        {
            var m = Regex.Match(t, @"CHANNEL\s*-?\s*([A-H])\b", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value.ToUpperInvariant();
        }
        return null;
    }

    public static List<CheckFinding> Check(List<RamModule> mods)
    {
        var f = new List<CheckFinding>();
        if (mods.Count == 0) { f.Add(new(null, "Pentes não informados", "O Windows não recebeu os dados da memória da placa-mãe.")); return f; }

        // Canais: dois pentes no mesmo canal (ou um pente só) cortam a banda da memória pela metade.
        var channels = mods.Select(m => m.Channel).Where(c => c != null).Distinct().Count();
        bool allKnown = mods.All(m => m.Channel != null);
        if (mods.Count == 1)
            f.Add(new(false, "Canal único (1 pente)", "Com um pente só, a memória usa metade da banda. Um segundo pente igual (dual channel) dá ganho real em jogos, principalmente com vídeo integrado."));
        else if (allKnown && channels >= 2)
            f.Add(new(true, "Dual channel ativo", $"{mods.Count} pentes divididos em {channels} canais."));
        else if (allKnown)
            f.Add(new(false, "Pentes no mesmo canal", "Os pentes estão no mesmo canal: a memória usa metade da banda. Mude um deles de slot (o manual da placa indica quais usar, normalmente A2 e B2)."));
        else
            f.Add(new(null, "Canais não informados", "A placa-mãe não informa os canais ao Windows. Confira no manual se os pentes estão nos slots recomendados."));

        // Pentes diferentes: funcionam, mas são a causa mais comum de instabilidade com XMP/EXPO.
        var parts = mods.Select(m => m.Part).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (parts.Count > 1)
            f.Add(new(false, "Pentes de modelos diferentes", $"Modelos: {string.Join(", ", parts)}. Funciona, mas é a causa nº 1 de travamento com XMP/EXPO. Depois de ativar o perfil, rode o teste de RAM do app por 30 min."));
        else if (parts.Count == 1 && mods.Count > 1)
            f.Add(new(true, "Pentes iguais", parts[0]));

        if (mods.Select(m => Math.Round(m.Gb)).Distinct().Count() > 1)
            f.Add(new(false, "Capacidades diferentes", "Parte da memória roda em canal único (modo flex). Para o máximo desempenho, use pentes de mesma capacidade."));

        // Velocidade abaixo do máximo informado pelo próprio pente.
        var slow = mods.Where(m => m.MaxMhz > 0 && m.Mhz > 0 && m.Mhz < m.MaxMhz).ToList();
        if (slow.Count > 0)
            f.Add(new(false, "Memória abaixo da velocidade", $"Rodando a {slow[0].Mhz} MHz, mas o pente informa {slow[0].MaxMhz} MHz. Ative o XMP/EXPO na BIOS."));

        // Tensão padrão JEDEC (DDR4 1,2 V · DDR5 1,1 V) sugere perfil XMP/EXPO desligado. Algumas placas informam errado: por isso é só indício.
        var m0 = mods[0];
        int jedec = m0.Type == Ddr4 ? 1200 : m0.Type == Ddr5 ? 1100 : 0;
        if (jedec > 0 && m0.MilliVolts > 0)
            f.Add(m0.MilliVolts <= jedec
                ? new(false, "XMP/EXPO provavelmente desligado",
                      $"A memória está na tensão padrão ({m0.MilliVolts / 1000.0:0.00} V). Pentes com perfil XMP/EXPO costumam usar mais (DDR4 ~1,35 V). " +
                      "Se a etiqueta do pente indica velocidade ou tensão maior, ative o perfil na BIOS: é o maior ganho de desempenho grátis. Algumas placas informam a tensão errada, confira na BIOS.")
                : new(true, "XMP/EXPO provavelmente ativo", $"Tensão acima do padrão ({m0.MilliVolts / 1000.0:0.00} V)."));
        return f;
    }

    /// <summary>Último resultado do Diagnóstico de Memória do Windows, no texto do próprio Windows (independe do idioma).</summary>
    public static string LastWindowsTest()
    {
        try
        {
            using var r = new EventLogReader(new EventLogQuery("System", PathType.LogName,
                "*[System[Provider[@Name='Microsoft-Windows-MemoryDiagnostics-Results']]]") { ReverseDirection = true });
            using var e = r.ReadEvent();
            if (e == null) return "Nunca rodou neste PC.";
            string text;
            try { text = e.FormatDescription()?.Trim() ?? ""; } catch { text = ""; }
            return $"{e.TimeCreated:dd/MM/yyyy HH:mm} · {(text.Length > 0 ? text : $"evento {e.Id}")}";
        }
        catch (Exception ex) { return $"Não foi possível ler: {ex.Message}"; }
    }
}
