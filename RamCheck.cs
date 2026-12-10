using System.Diagnostics.Eventing.Reader;
using System.Management;
using System.Text.RegularExpressions;

namespace ResetExplode;

/// <summary>Um pente de memória como o Windows informa (SMBIOS).</summary>
public sealed record RamModule(string Slot, string? Channel, string Maker, string Part, double Gb,
                               int MaxMhz, int Mhz, int Type)
{
    public string Title => $"{Slot}{(Channel != null ? $" · canal {Channel}" : "")} · {Gb:0} GB";
    public string Detail => $"{Maker} {Part}".Trim() + $" · {Mhz} MHz";
}

/// <summary>Resultado de uma verificação: Ok = true (certo), false (atenção) ou null (só informação).</summary>
public sealed record CheckFinding(bool? Ok, string Title, string Detail)
{
    public string Badge => Ok switch { true => "OK", false => "ATENÇÃO", null => "INFO" };
    /// <summary>Botão de solução: "tweak:&lt;id&gt;" aplica o ajuste, "nav:&lt;NavX&gt;" abre a aba, "uri:&lt;ms-settings&gt;" abre o Windows, "bios:&lt;xmp|rebar&gt;" mostra o caminho.</summary>
    public string? Fix { get; init; }
    public string? FixLabel { get; init; }
    public bool HasFix => Fix != null;
}

/// <summary>Aba RESET EXPLODE · Memória RAM: confere a configuração dos pentes. Só leitura.</summary>
public static class RamCheck
{
    private const int Ddr4 = 26, Ddr5 = 34;

    public static List<RamModule> Modules()
    {
        var list = new List<RamModule>();
        using var s = new ManagementObjectSearcher(
            "SELECT DeviceLocator, BankLabel, Manufacturer, PartNumber, Capacity, Speed, ConfiguredClockSpeed, SMBIOSMemoryType FROM Win32_PhysicalMemory");
        foreach (ManagementObject mo in s.Get())
        {
            string Str(string n) => mo[n]?.ToString()?.Trim() ?? "";
            int Int(string n) => mo[n] is { } v ? Convert.ToInt32(v) : 0;
            string maker = Str("Manufacturer");
            if (maker.Equals("Unknown", StringComparison.OrdinalIgnoreCase)) maker = "";
            list.Add(new RamModule(Str("DeviceLocator"), ChannelOf(Str("BankLabel"), Str("DeviceLocator")), maker, Str("PartNumber"),
                                   Convert.ToUInt64(mo["Capacity"] ?? 0UL) / 1073741824.0,
                                   Int("Speed"), Int("ConfiguredClockSpeed"), Int("SMBIOSMemoryType")));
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
            f.Add(new(false, "Pentes de modelos diferentes",
                      $"{string.Join(" + ", parts)}. Funciona, mas é a causa nº 1 de travamento com XMP/EXPO. O que fazer: " +
                      "1) rode o teste de estresse de RAM por 30 min; sem erro, está tudo certo. " +
                      "2) Com erro ou travamentos: na BIOS, baixe um degrau a frequência (ex.: 3200 → 3000) ou aumente a latência (ex.: CL16 → CL18). " +
                      "3) Solução definitiva: um kit com 2 pentes iguais.") { FixLabel = "TESTAR RAM", Fix = "nav:NavStress" });
        else if (parts.Count == 1 && mods.Count > 1)
            f.Add(new(true, "Pentes iguais", parts[0]));

        if (mods.Select(m => Math.Round(m.Gb)).Distinct().Count() > 1)
            f.Add(new(false, "Capacidades diferentes", "Parte da memória roda em canal único (modo flex). Para o máximo desempenho, use pentes de mesma capacidade."));

        // Velocidade abaixo do máximo informado pelo próprio pente.
        var slow = mods.Where(m => m.MaxMhz > 0 && m.Mhz > 0 && m.Mhz < m.MaxMhz).ToList();
        if (slow.Count > 0)
            f.Add(new(false, "Memória abaixo da velocidade", $"Rodando a {slow[0].Mhz} MHz, mas o pente informa {slow[0].MaxMhz} MHz. Ative o XMP/EXPO na BIOS.") { FixLabel = "COMO ATIVAR", Fix = "bios:xmp" });

        // XMP/EXPO pela velocidade: sem perfil, DDR4 sobe em 2133–2666 e DDR5 em 4800. A tensão do SMBIOS não serve:
        // muitas placas informam a do SPD padrão (1,2 V) mesmo com XMP ligado.
        int mhz = mods.Min(m => m.Mhz), basic = mods[0].Type == Ddr4 ? 2666 : mods[0].Type == Ddr5 ? 4800 : 0;
        if (basic > 0 && mhz > 0)
            f.Add(mhz <= basic
                ? new(false, "XMP/EXPO provavelmente desligado",
                      $"A memória roda a {mhz} MHz, a velocidade padrão. Se a etiqueta do pente indica mais (ex.: 3200, 3600, 6000), " +
                      "ative o perfil XMP/EXPO na BIOS: é o maior ganho de desempenho grátis.") { FixLabel = "COMO ATIVAR", Fix = "bios:xmp" }
                : new(true, "Memória acima da velocidade padrão", $"{mhz} MHz: perfil XMP/EXPO ativo, ou pente rápido de fábrica."));
        return f;
    }

    /// <summary>Caminho do ajuste na BIOS conforme a marca da placa-mãe. Os menus mudam com a versão: por isso "geralmente".</summary>
    public static string BiosGuide(string what, string maker)
    {
        bool Is(params string[] n) => n.Any(x => maker.Contains(x, StringComparison.OrdinalIgnoreCase));
        string brand = Is("ASRock") ? "ASRock" : Is("ASUS") ? "ASUS" : Is("Micro-Star", "MSI") ? "MSI" : Is("Gigabyte") ? "Gigabyte" : "";
        string path = (what, brand) switch
        {
            ("xmp", "ASRock") => "OC Tweaker → DRAM Configuration → Load XMP Setting (ou DRAM Profile) → Profile 1",
            ("xmp", "ASUS") => "Ai Tweaker → Ai Overclock Tuner → XMP I / D.O.C.P / EXPO",
            ("xmp", "MSI") => "OC → A-XMP / EXPO → Profile 1",
            ("xmp", "Gigabyte") => "Tweaker → Extreme Memory Profile (X.M.P.) → Profile 1",
            ("xmp", _) => "procure XMP, EXPO, D.O.C.P ou DRAM Profile no menu de memória/overclock",
            ("rebar", "ASRock") => "Advanced → PCI Configuration → Above 4G Decoding = Enabled e C.A.M. / Re-Size BAR = Enabled",
            ("rebar", "ASUS") => "Advanced → PCI Subsystem Settings → Above 4G Decoding = Enabled e Re-Size BAR Support = Auto",
            ("rebar", "MSI") => "Settings → Advanced → PCI Subsystem Settings → Above 4G memory = Enabled e Re-Size BAR Support = Enabled",
            ("rebar", "Gigabyte") => "Settings → IO Ports → Above 4G Decoding = Enabled e Re-Size BAR Support = Auto",
            ("rebar", _) => "procure Above 4G Decoding e Re-Size BAR (ou Smart Access Memory / C.A.M.) e ative os dois",
            _ => "",
        };
        string tail = what == "rebar"
            ? "Exige o Windows instalado em modo UEFI (disco GPT) e o CSM desligado. Se o Windows não iniciar, volte o CSM para ligado."
            : "Depois de ativar, rode o teste de estresse de RAM do app por 30 min. Se o PC travar ou não ligar, a placa costuma voltar sozinha ao padrão após 3 tentativas.";
        return $"Entre na BIOS (Del ou F2 ao ligar o PC).\n\n{(brand.Length > 0 ? $"Placa {brand}, geralmente em:" : "Na sua placa:")}\n{path}\n\nSalve e saia (F10).\n\n{tail}";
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
