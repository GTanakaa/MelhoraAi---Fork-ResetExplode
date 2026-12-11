using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Management;
using System.Text.RegularExpressions;

namespace ResetExplode;

/// <summary>Um sinal de instabilidade encontrado no registro do Windows.</summary>
public sealed record GpuSignal(DateTime When, string Kind, string Title, string Detail)
{
    public string WhenText => $"{When:dd/MM HH:mm}";
}

/// <summary>O que dá para saber do ajuste atual da placa sem mexer nela.</summary>
public sealed record TuneState(string Gpu, string Vendor, int? CoreOffset, int? MemOffset, bool PowerChanged, bool Afterburner, bool Adrenalin)
{
    public string Summary
    {
        get
        {
            var p = new List<string> { Gpu.Length > 0 ? Gpu : "Placa de vídeo não identificada" };
            if (CoreOffset is int c && c != 0) p.Add($"offset de núcleo {c:+#;-#} MHz");
            if (MemOffset is int m && m != 0) p.Add($"offset de memória {m:+#;-#} MHz");
            if (PowerChanged) p.Add("limite de energia alterado");
            if (Afterburner) p.Add("MSI Afterburner aberto (curva/perfil dele não é visível para outros apps)");
            if (Adrenalin) p.Add("AMD Software (Adrenalin) aberto");
            return string.Join(" · ", p);
        }
    }
}

public sealed record TuneAdvice(string Verdict, List<string> Steps, string Reference, List<string> Method);

/// <summary>Programa de ajuste da placa (Afterburner, AMD Software). Exe nulo = não instalado. InApp = aba MELHORA OC deste app.</summary>
public sealed record TuneTool(string Name, string? Exe, string Download, string Why, bool InApp = false)
{
    public bool Installed => InApp || Exe != null;
    public string Status => InApp ? "NESTE APP" : Installed ? "INSTALADO" : "NÃO ENCONTRADO";
    public string ActionLabel => InApp ? "ABRIR AQUI" : Installed ? "ABRIR" : "BAIXAR (SITE OFICIAL)";
}

/// <summary>
/// Aba MELHORA DESEMPENHO · Assistente UV/OC: lê travamentos ligados à placa de vídeo e indica o caminho mais seguro.
/// Só leitura: nunca altera a placa. Funciona com NVIDIA e AMD (os sinais vêm do registro do Windows).
/// </summary>
public static class GpuTuneAdvisor
{
    // Módulos do driver de vídeo / DirectX que aparecem como "módulo com falha" quando um jogo cai por GPU instável.
    private static readonly string[] GpuModules =
    [
        "nvwgf2um", "nvd3dum", "nvoglv", "nvgpucomp", "nvcuda", "nvlddmkm", "nvapi",
        "amdxx64", "amdxc64", "atiumd", "atidxx", "amdvlk", "atio6axx", "amdihk", "amdenc",
        "d3d12core", "d3d11", "dxgi", "vulkan-1",
    ];

    // Telas azuis: códigos de vídeo apontam para a GPU; 0x124/0x101/0x1A/0x50 costumam ser CPU ou RAM.
    private static readonly Dictionary<long, (string Kind, string Name)> BugChecks = new()
    {
        [0x116] = ("gpu", "VIDEO_TDR_FAILURE"), [0x117] = ("gpu", "VIDEO_TDR_TIMEOUT_DETECTED"),
        [0x119] = ("gpu", "VIDEO_SCHEDULER_INTERNAL_ERROR"), [0x10E] = ("gpu", "VIDEO_MEMORY_MANAGEMENT_INTERNAL"),
        [0x113] = ("gpu", "VIDEO_DXGKRNL_FATAL_ERROR"), [0x141] = ("gpu", "VIDEO_ENGINE_TIMEOUT_DETECTED"),
        [0x124] = ("cpu", "WHEA_UNCORRECTABLE_ERROR"), [0x101] = ("cpu", "CLOCK_WATCHDOG_TIMEOUT"),
        [0x1A] = ("cpu", "MEMORY_MANAGEMENT"), [0x50] = ("cpu", "PAGE_FAULT_IN_NONPAGED_AREA"),
        [0x3B] = ("other", "SYSTEM_SERVICE_EXCEPTION"), [0xD1] = ("other", "DRIVER_IRQL_NOT_LESS_OR_EQUAL"),
        [0x9F] = ("other", "DRIVER_POWER_STATE_FAILURE"),
    };

    // ------------------------------------------------------------------ leitura

    public static TuneState ReadState()
    {
        string gpu = GpuName();
        string vendor = Regex.IsMatch(gpu, "NVIDIA|GeForce|RTX|GTX", RegexOptions.IgnoreCase) ? "NVIDIA"
                      : Regex.IsMatch(gpu, "AMD|Radeon", RegexOptions.IgnoreCase) ? "AMD" : "";
        int? core = null, mem = null; bool power = false;
        if (vendor == "NVIDIA" && Nvml.Devices() is { Count: > 0 } d)
        {
            var h = d[0].Handle;
            core = Nvml.ClockOffsetMhz(h, Nvml.ClockGraphics);
            mem = Nvml.ClockOffsetMhz(h, Nvml.ClockMem);
            power = Nvml.PowerLimitMw(h) is uint lim && Nvml.PowerDefaultMw(h) is uint def && Math.Abs((long)lim - def) > 1000;
        }
        return new(gpu, vendor, core, mem, power, Running("MSIAfterburner"), Running("RadeonSoftware"));
    }

    private static bool Running(string name)
    {
        try { var p = Process.GetProcessesByName(name); foreach (var x in p) x.Dispose(); return p.Length > 0; }
        catch { return false; }
    }

    private static string GpuName()
    {
        try
        {
            using var s = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController");
            var names = s.Get().Cast<ManagementObject>().Select(m => m["Name"]?.ToString() ?? "").ToList();
            return names.FirstOrDefault(n => Regex.IsMatch(n, "NVIDIA|GeForce|Radeon|AMD", RegexOptions.IgnoreCase)) ?? names.FirstOrDefault() ?? "";
        }
        catch { return ""; }
    }

    public static List<GpuSignal> ReadSignals(int days = 14)
    {
        string t = DateTime.Now.AddDays(-days).ToUniversalTime().ToString("o");
        var list = new List<GpuSignal>();

        foreach (var r in Read("System", $"*[System[((Provider[@Name='nvlddmkm'] and (EventID=13 or EventID=14 or EventID=153)) or (Provider[@Name='Display'] and EventID=4101) or (Provider[@Name='amdkmdag'] and (Level=1 or Level=2 or Level=3))) and TimeCreated[@SystemTime>='{t}']]]"))
            list.Add(new(r.TimeCreated ?? DateTime.MinValue, "gpu", "Driver de vídeo reiniciou (TDR)", $"{r.ProviderName} {r.Id}: a placa parou de responder e o Windows reiniciou o driver."));

        foreach (var r in Read("System", $"*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41 and TimeCreated[@SystemTime>='{t}']]]"))
        {
            long code = BugCheckOf(r);
            if (code == 0) continue; // sem tela azul: queda de energia/travamento, já coberto na aba Quedas
            var (kind, name) = BugChecks.GetValueOrDefault(code, ("other", "código desconhecido"));
            list.Add(new(r.TimeCreated ?? DateTime.MinValue, kind, $"Tela azul 0x{code:X} ({name})",
                         kind == "gpu" ? "Erro do subsistema de vídeo." : kind == "cpu" ? "Costuma ser CPU ou RAM instável, não a placa de vídeo." : "Driver ou software."));
        }

        foreach (var r in Read("System", $"*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and TimeCreated[@SystemTime>='{t}']]]"))
            list.Add(new(r.TimeCreated ?? DateTime.MinValue, "cpu", "Erro de hardware (WHEA)", "CPU, RAM ou PCIe reportou erro."));

        foreach (var r in Read("Application", $"*[System[Provider[@Name='Application Error'] and EventID=1000 and TimeCreated[@SystemTime>='{t}']]]"))
        {
            string app = Prop(r, 0), module = Prop(r, 3);
            if (IsGpuModule(module))
                list.Add(new(r.TimeCreated ?? DateTime.MinValue, "app", $"{app} fechou sozinho", $"Falha em {module}, que é do driver de vídeo/DirectX."));
        }
        return list.OrderByDescending(s => s.When).ToList();
    }

    internal static bool IsGpuModule(string module)
    {
        string m = Path.GetFileNameWithoutExtension(module).ToLowerInvariant();
        return m.Length > 0 && GpuModules.Any(g => m.StartsWith(g, StringComparison.Ordinal));
    }

    private static long BugCheckOf(EventRecord r)
    {
        try
        {
            var x = System.Xml.Linq.XElement.Parse(r.ToXml());
            var v = x.Descendants().FirstOrDefault(e => e.Name.LocalName == "Data" && e.Attribute("Name")?.Value == "BugcheckCode")?.Value;
            return long.TryParse(v, out var c) ? c : 0;
        }
        catch { return 0; }
    }

    private static string Prop(EventRecord r, int i)
    {
        try { return r.Properties.Count > i ? r.Properties[i].Value?.ToString() ?? "" : ""; } catch { return ""; }
    }

    private static IEnumerable<EventRecord> Read(string log, string xpath)
    {
        EventLogReader reader;
        try { reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, xpath) { ReverseDirection = true }); }
        catch { yield break; }
        using (reader)
            for (EventRecord? rec = reader.ReadEvent(); rec != null; rec = reader.ReadEvent())
                using (rec) yield return rec;
    }

    // ------------------------------------------------------------------ ferramentas de ajuste

    /// <summary>Qual programa usar para ajustar esta placa, na ordem recomendada.</summary>
    public static List<TuneTool> Tools(TuneState s)
    {
        var ab = new TuneTool("MSI Afterburner", FindAfterburner(), "https://www.msi.com/Landing/afterburner/graphics-cards",
            s.Vendor == "AMD" ? "Também ajusta Radeon, mas nas mais recentes o controle de tensão costuma ser limitado. Use se preferir a interface dele."
                              : "Ferramenta mais usada para undervolt e overclock em placas NVIDIA (curva de tensão com Ctrl+F).");
        if (s.Vendor != "AMD")
            return [new TuneTool("MELHORA OC (dentro do app)", null, "", "Ajusta aqui mesmo, pelo driver oficial: limite de energia e teto de clock (undervolt simples). " +
                "Volta ao padrão ao reiniciar o PC. Para a curva ponto a ponto, use o Afterburner; não use os dois ao mesmo tempo.", InApp: true), ab];
        var amd = new TuneTool("AMD Software (Adrenalin)", Existing(@"C:\Program Files\AMD\CNext\CNext\RadeonSoftware.exe"),
            "https://www.amd.com/en/support/download/drivers.html",
            IsPolaris(s.Gpu) ? "Recomendado para RX 400/500: tem a tabela de estados com clock e tensão de cada um."
                             : "Recomendado para Radeon: é a ferramenta oficial de undervolt, overclock e curva da ventoinha.");
        return [amd, ab];
    }

    private static string? FindAfterburner()
    {
        // O instalador não grava InstallLocation; a pasta vem do ícone do desinstalador.
        foreach (var root in new[] { @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Afterburner", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Afterburner" })
        {
            try
            {
                using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(root);
                if (k?.GetValue("DisplayIcon") is string icon && Path.GetDirectoryName(icon.Trim('"')) is string dir
                    && Existing(Path.Combine(dir, "MSIAfterburner.exe")) is string exe) return exe;
            }
            catch { }
        }
        return Existing(@"C:\Program Files (x86)\MSI Afterburner\MSIAfterburner.exe");
    }

    private static string? Existing(string path) => File.Exists(path) ? path : null;

    // ------------------------------------------------------------------ diagnóstico

    /// <param name="uv">O usuário fez undervolt.</param>
    /// <param name="ocCore">Aumentou o clock do núcleo.</param>
    /// <param name="ocMem">Aumentou o clock da memória de vídeo.</param>
    /// <param name="hot">O usuário relata que a placa esquenta demais (em alguns jogos).</param>
    public static TuneAdvice Advise(TuneState s, List<GpuSignal> signals, bool uv, bool ocCore, bool ocMem, bool hot = false)
    {
        var a = Crashes(s, signals, uv, ocCore, ocMem);
        if (!hot) return a;
        // Temperatura vem antes: é o problema relatado. Os sinais de travamento continuam embaixo.
        bool quiet = signals.Count == 0;
        return a with
        {
            Verdict = "Placa esquentando: siga do passo mais simples e sem risco para o mais trabalhoso." + (quiet ? "" : " " + a.Verdict),
            Steps = [.. HeatSteps(s), .. quiet ? [] : a.Steps],
        };
    }

    internal static bool IsPolaris(string gpu) => Regex.IsMatch(gpu, @"RX\s*(4[678]0|5[4-9]0)\b", RegexOptions.IgnoreCase);

    internal static List<string> HeatSteps(TuneState s)
    {
        bool amd = s.Vendor == "AMD", polaris = IsPolaris(s.Gpu);
        var st = new List<string>
        {
            "Meça no jogo que esquenta: ligue o Overlay do app e anote temperatura, uso da GPU e clock. Jogos como Deadlock e Battlefield deixam a GPU em 100% o tempo todo; TFT e CS2 costumam deixar folga, por isso não esquentam.",
            "Limite o FPS (maior efeito e zero risco): " + (amd ? "Radeon Chill ou limite de FPS no AMD Software" : "limite de FPS no Painel de Controle NVIDIA") +
                " ou no próprio jogo, na frequência do monitor ou um pouco abaixo. Sem limite, a placa trabalha no máximo mesmo quando não precisa.",
        };
        if (polaris)
            st.Add("Undervolt na tabela de estados (AMD Software → Desempenho → Ajuste → Manual → Ajuste da GPU → Avançado, tensão manual): " +
                   "o estado 7 da RX 580 vem com ~1340 MHz a ~1150 mV. Comece em 1100 mV no mesmo clock; para um undervolt pesado, " +
                   "1250–1300 MHz a ~1000–1050 mV (perde poucos % de FPS e esquenta bem menos). Faça o mesmo no estado 6. Travou: +25 mV.");
        else
            st.Add(amd ? "Undervolt no AMD Software (Ajuste da GPU → tensão): comece com -50 mV, teste no jogo que esquenta e desça de 10 em 10 mV."
                       : "Undervolt no Afterburner (curva, Ctrl+F): achate a curva perto do clock de fábrica com menos tensão (veja o ponto de partida abaixo).");
        st.Add("Limite de energia -10% a -20%" + (amd ? " (AMD Software → Ajuste da GPU → Limite de energia)." : " (Afterburner → Power Limit).") +
               " Junto com o undervolt, é o que mais derruba a temperatura.");
        st.Add("Curva da ventoinha mais agressiva (ex.: 70% a partir de 70 °C). Se a ventoinha não passar de certa rotação ou fizer barulho, ela pode estar gasta.");
        st.Add("Se mesmo assim esquentar: suspeite das almofadas térmicas (thermal pads) da memória e dos reguladores de energia (VRM). " +
               "Na limpeza costumam trocar só a pasta; pad faltando, rasgado ou de espessura errada faz a placa superaquecer ou desligar por proteção. " +
               "Confira também o fluxo de ar do gabinete (ventoinha puxando ar frio pela frente e jogando o quente para fora).");
        return st;
    }

    private static TuneAdvice Crashes(TuneState s, List<GpuSignal> signals, bool uv, bool ocCore, bool ocMem)
    {
        bool amd = s.Vendor == "AMD";
        int gpu = signals.Count(x => x.Kind is "gpu" or "app");
        int cpu = signals.Count(x => x.Kind == "cpu");
        bool tuned = uv || ocCore || ocMem;
        var steps = new List<string>();
        string verdict;

        if (gpu == 0 && cpu == 0)
        {
            verdict = tuned
                ? "Nenhum sinal de instabilidade da placa nos últimos 14 dias. Seu ajuste parece estável."
                : "Nenhum sinal de instabilidade da placa nos últimos 14 dias.";
            if (tuned)
            {
                steps.Add("Confirme em jogos pesados em DirectX 12 (30 min ou mais): benchmark passando não garante estabilidade em todos os jogos.");
                steps.Add("Se um jogo travar ou fechar sozinho, volte aqui: o assistente vai ler o que aconteceu.");
            }
            return new(verdict, steps, Reference(s.Gpu), Method(s.Gpu, amd));
        }

        if (gpu > 0)
        {
            verdict = tuned
                ? $"{gpu} travamentos ligados à placa de vídeo. Com undervolt/overclock ativo, a causa mais provável é o ajuste."
                : $"{gpu} travamentos ligados à placa de vídeo, sem ajuste informado.";
            // Ordem: primeiro o que mais causa travamento e é mais fácil de isolar.
            if (ocMem)
                steps.Add(amd ? "Volte a memória (VRAM) para o padrão ou reduza 50–100 MHz: overclock de memória é o que mais derruba jogos e é o mais fácil de isolar."
                              : "Reduza o overclock de memória em 250–500 MHz (ou volte a 0): é o que mais derruba jogos e o mais fácil de isolar.");
            if (uv)
                steps.Add(amd ? "Diminua o undervolt em 10–20 mV (ex.: -100 mV → -80 mV). Muitas RX passam em benchmark com -100 mV e travam em jogo; -50 a -80 mV é o mais comum de ficar estável."
                              : "Dê mais tensão ao ponto da curva: suba 1 ou 2 degraus (+12 a +25 mV) mantendo o clock, ou baixe o clock 15–30 MHz no mesmo mV.");
            if (ocCore)
                steps.Add(amd ? "Reduza a frequência máxima em 50 MHz." : "Reduza o offset de núcleo em 30–50 MHz.");
            if (tuned)
            {
                steps.Add("Mude uma coisa por vez e teste o mesmo jogo que travou por 30 min. Achou o ponto estável? Deixe uma margem de mais um degrau.");
                steps.Add("Se travar até com tudo no padrão, o ajuste não é a causa: siga os passos abaixo.");
            }
            steps.Add("Driver: instale a versão mais recente do site oficial com \"instalação limpa\" (ou DDU no modo de segurança, se travava antes).");
            steps.Add("Temperatura e energia: confira se a placa passa de 85 °C (hotspot 100 °C) e se os cabos de energia da placa estão bem encaixados, sem adaptadores frouxos.");
        }
        else verdict = "Nenhum travamento ligado à placa de vídeo.";

        if (cpu > 0)
        {
            verdict += $" {cpu} sinais de CPU/RAM (WHEA ou tela azul típica de processador/memória): isso não é a placa de vídeo.";
            steps.Add("Para os sinais de CPU/RAM: desfaça overclock/Curve Optimizer da CPU, teste a RAM (aba Memória RAM) e, se usa XMP com pentes diferentes, baixe um degrau a frequência.");
        }
        return new(verdict, steps, Reference(s.Gpu), Method(s.Gpu, amd));
    }

    /// <summary>Ponto de partida por família, a partir de relatos de usuários (TechPowerUp, Overclockers UK, EVGA, Tom's Hardware,
    /// Guru3D, ComputerBase, Igor's Lab, pesquisa de 12/2026). É referência, não garantia: cada chip é diferente.</summary>
    internal static string Reference(string gpu)
    {
        bool M(string p) => Regex.IsMatch(gpu, p, RegexOptions.IgnoreCase);
        return true switch
        {
            _ when IsPolaris(gpu) => "RX 400/500 (Polaris): o estado 7 da RX 580 vem com ~1340 MHz a ~1150 mV (AMD). Relatos variam muito: uma faz 1400 MHz a 1080 mV, outras não aceitam nem -20 mV ou ficam instáveis abaixo de 1050 mV. Comece com -50 mV.",
            _ when M(@"RTX\s*50\d0") => "RTX 50: relatos estáveis entre 0,88 V e 0,95 V perto do boost de fábrica (ex.: 5080 a 3000 MHz @ 0,950 V; 5070 a 2920 MHz @ 0,88 V). Comece em 0,950 V.",
            _ when M(@"RTX\s*40\d0") => "RTX 40: comece em ~2700 MHz @ 0,950 V. Relatos de 4070: 2610 MHz @ 0,91 V (~25% menos consumo) e 2805 MHz @ 1,0 V. Não há dados específicos de toda a linha (ex.: 4060 Ti): use como ponto de partida e teste.",
            _ when M(@"RTX\s*30\d0") => "RTX 30: o ponto mais comum é ~1900 MHz @ 0,875–0,900 V (3080: 1900 MHz @ 0,887 V, ~80 W a menos). Há placas que travam a 0,85 V e passam a 0,875 V.",
            _ when M(@"RX\s*90\d0") => "RX 9000: -50 a -80 mV é o mais estável em jogos. -100 mV funciona em muitas, mas há relatos de passar no benchmark e travar em jogo.",
            _ when M(@"RX\s*7\d00") => "RX 7000: 7800 XT costuma ficar estável entre 1080 e 1100 mV (padrão ~1150 mV). Nas 7900 não existe valor universal: comece com -50 mV.",
            _ when M(@"RX\s*6[89]\d0") => "RX 6800/6900: de ~1150 mV para 1050–1100 mV é comum; algumas passam abaixo.",
            _ when M(@"RX\s*6[67]\d0") => "RX 6600/6700: ganho de undervolt costuma ser pequeno nessa linha. Comece com -25 a -50 mV.",
            _ => "Sem referência da comunidade coletada para esta placa: comece conservador (pouca redução de tensão) e use o método abaixo.",
        };
    }

    internal static List<string> Method(string gpu, bool amd) => IsPolaris(gpu)
        ?
        [
            "AMD Software (Adrenalin) → Desempenho → Ajuste → Manual → Ajuste da GPU → Avançado. Salve o perfil padrão antes (Exportar).",
            "Ligue o controle de tensão manual. As RX 400/500 mostram uma tabela de estados (1 a 7): o 7 é o que roda nos jogos.",
            "Baixe só a tensão do estado 7 (e do 6) em 25–50 mV, mantendo o clock. Teste 30 min no jogo mais pesado.",
            "Passou? Desça mais 25 mV. Travou ou deu tela preta? Volte 25 mV do ponto que travou e salve.",
            "Alternativa: MSI Afterburner também ajusta essas placas (ative o controle de tensão nas configurações dele).",
        ]
        : amd
        ?
        [
            "AMD Software (Adrenalin) → Desempenho → Ajuste → Manual → Ajuste da GPU. Salve o perfil padrão antes (Exportar).",
            "Ative \"Tensão\" (offset ou máxima, conforme a geração) e comece com -50 mV. Não mexa em memória nem limite de energia ainda.",
            "Teste 30 min em um jogo pesado. Passou? Desça 10 mV e repita.",
            "Travou? Volte 20 mV do ponto que travou (margem de segurança) e salve.",
            "Só depois, se quiser, ajuste memória ou limite de energia, um de cada vez.",
        ]
        :
        [
            "MSI Afterburner: salve o perfil padrão antes (botão Salvar → slot 1).",
            "Baixe o Core Clock em -200 a -250 MHz para descer a curva inteira. Abra a curva (Ctrl+F).",
            "Escolha a tensão de partida da referência acima, suba só esse ponto até o clock alvo e achate o que vem depois (Shift+arrastar ou L). Aplique.",
            "Teste 30 min em um jogo pesado em DirectX 12 e confira se o clock fica onde você pôs.",
            "Passou? Desça um degrau de tensão (12–25 mV) e repita. Travou? Volte 2 degraus (margem) e salve no slot.",
            "Overclock de memória só depois, separado: +250 MHz por vez.",
        ];
}
