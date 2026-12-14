using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace ResetExplode;

/// <summary>Um monitor ligado à área de trabalho: frequência atual e a maior disponível na mesma resolução.</summary>
public sealed record DisplayInfo(string Adapter, int Width, int Height, int Hz, int MaxHz, string Device = "", int[]? Rates = null)
{
    private static readonly string[] VirtualHints = ["Parsec", "Virtual", "Sunshine", "SudoMaker", "IddSample", "Indirect", "Remote", "Spacedesk"];
    public bool IsVirtual => VirtualHints.Any(h => Adapter.Contains(h, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Aba MELHORA FERRAMENTAS · Checkup: configurações que realmente custam desempenho, numa tela só. Só leitura.</summary>
public static class PerfCheckup
{
    public static List<CheckFinding> Run()
    {
        var f = new List<CheckFinding>();
        Safe(f, "Ajustes do Windows", () => Tweaks(f));
        Safe(f, "Processador", () => f.AddRange(X3dCheck.Run()));
        Safe(f, "Placa de vídeo", () => Gpu(f));
        Safe(f, "Monitores", () => f.AddRange(Displays(DisplayInfo())));
        Safe(f, "Memória RAM", () => f.AddRange(RamCheck.Check(RamCheck.Modules()).Where(x => x.Ok != true || x.Title.StartsWith("Dual") || x.Title.StartsWith("Memória acima"))));
        Safe(f, "Disco do sistema", () => f.Add(SystemDisk()));
        Safe(f, "Jogos", () => f.AddRange(GamesOnHdd(GameLibrary.Scan([]), DiskOptimize.MediaByLetter().ToDictionary(x => x.Key, x => x.Value.Media), FreeBytes)));
        // Atenção primeiro, depois informação, depois o que já está certo.
        return f.OrderBy(x => x.Ok switch { false => 0, null => 1, true => 2 }).ToList();
    }

    private static void Safe(List<CheckFinding> f, string area, Action a)
    {
        try { a(); } catch (Exception ex) { f.Add(new(null, $"{area}: não foi possível verificar", ex.Message)); }
    }

    // Reaproveita os ajustes da aba Otimização (mesma leitura, mesma gravação com backup). Mouse não muda desempenho: fica de fora.
    private static void Tweaks(List<CheckFinding> f)
    {
        string gpu = GpuNames();
        foreach (var t in WindowsTweaks.All().Where(t => t.Id != "mouse"))
            f.Add(t.Read() switch
            {
                true => new(true, t.Title, When(t.Id, gpu)),
                false => new(false, t.Title, When(t.Id, gpu)) { FixLabel = "ATIVAR", Fix = $"tweak:{t.Id}" }, // o efeito aparece na confirmação
                null => new(null, t.Title, "Não foi possível ler o estado."),
            });
    }

    /// <summary>Quando vale a pena ter o ajuste ligado, em uma frase.</summary>
    internal static string When(string id, string gpu) => id switch
    {
        "power" => "Vale em PC de mesa. Em notebook na bateria, o Equilibrado dura mais.",
        "gamemode" => "Deixe sempre ligado: é o padrão do Windows 11 e não tem lado ruim.",
        "gamedvr" => "Desligue se você não usa o \"gravar o que aconteceu\" do Xbox Game Bar (Win+Alt+G).",
        "windowed" => "Vale para quem joga em janela ou tela cheia sem bordas. Não muda nada em tela cheia exclusiva.",
        "hags" => Regex.IsMatch(gpu, @"RTX\s*[45]0\d0", RegexOptions.IgnoreCase)
            ? "Sua placa (RTX 40/50) precisa dele para o Frame Generation do DLSS: recomendado ligar. Se algum jogo ou gravação passar a engasgar, desligue (é reversível)."
            : "Vale em placas recentes (NVIDIA GTX 10 em diante, AMD RX 5000 em diante). Em placas antigas ou se algum jogo engasgar, deixe desligado.",
        _ => "",
    };

    private static string GpuNames()
    {
        try
        {
            using var s = new System.Management.ManagementObjectSearcher("SELECT Name FROM Win32_VideoController");
            return string.Join(" | ", s.Get().Cast<System.Management.ManagementObject>().Select(m => m["Name"]?.ToString()));
        }
        catch { return ""; }
    }

    private static void Gpu(List<CheckFinding> f)
    {
        var devs = Nvml.Devices();
        if (devs.Count == 0) { f.Add(new(null, "PCIe e Resizable BAR", "Verificação disponível só para placas NVIDIA por enquanto.")); return; }
        var h = devs[0].Handle;

        if (Nvml.CurPcieWidth(h) is uint cur && Nvml.MaxPcieWidth(h) is uint max)
            f.Add(PcieFinding(cur, max));

        if (Nvml.Bar1(h) is Nvml.Memory bar)
            f.Add(bar.Total > 256UL * 1024 * 1024
                ? new(true, "Resizable BAR ativo", "A CPU acessa toda a memória da placa de vídeo de uma vez.")
                : new(false, "Resizable BAR desligado", "Ganho de 0 a 10% dependendo do jogo, sem lado ruim. Ativa na BIOS.") { FixLabel = "COMO ATIVAR", Fix = "bios:rebar" });
    }

    // Só a largura: a geração (Gen3/Gen4) cai sozinha em repouso para economizar energia, não é defeito.
    internal static CheckFinding PcieFinding(uint cur, uint max) => cur >= max
        ? new(true, $"Placa de vídeo em PCIe x{cur}", "Usando todas as vias que a placa e o slot permitem.")
        : new(false, $"Placa de vídeo em PCIe x{cur} (de x{max})",
              "A placa está usando menos vias do que pode. Confira se está no slot principal (o mais perto da CPU), bem encaixada, e se não há SSD M.2 dividindo as vias com ela.");

    internal static IEnumerable<CheckFinding> Displays(List<DisplayInfo> list)
    {
        foreach (var d in list)
        {
            string name = $"{d.Width}x{d.Height} @ {d.Hz} Hz";
            if (d.IsVirtual)
                yield return new(null, $"Tela virtual ({d.Adapter})", $"{name}. É de acesso remoto/streaming: segue o monitor do aparelho que conecta.");
            else if (d.MaxHz > d.Hz)
                yield return new(false, $"Monitor abaixo da frequência máxima ({d.Hz} de {d.MaxHz} Hz)",
                                 $"{name}. Mais Hz deixa a imagem mais fluida em jogos e no dia a dia. Escolha a taxa abaixo (o Windows pergunta se quer manter e volta sozinho em 15 s). " +
                                 "Se a taxa que você espera não aparecer, troque o cabo (DisplayPort ou HDMI 2.0+). " +
                                 "Se este PC é host de Parsec/Moonlight/Steam Link, o app de streaming pode ter ajustado para a tela do aparelho cliente: aí está certo.")
                             { FixLabel = d.Device.Length > 0 ? "ESCOLHER Hz" : "ABRIR TELA", Fix = d.Device.Length > 0 ? "hz:" + d.Device : "uri:ms-settings:display-advanced" };
            else
                yield return new(true, $"Monitor na frequência máxima ({d.Hz} Hz)", name);
        }
    }

    private static long FreeBytes(string letter)
    {
        try { var d = new DriveInfo(letter); return d.IsReady && d.DriveType == DriveType.Fixed ? d.AvailableFreeSpace : -1; }
        catch { return -1; }
    }

    /// <summary>
    /// Jogos instalados num HD quando o PC tem SSD: no HD o jogo carrega bem mais devagar e pode engasgar ao carregar partes do mapa.
    /// Só avisa; mover é pela própria loja. Sem SSD não há para onde mover: não diz nada.
    /// </summary>
    internal static IEnumerable<CheckFinding> GamesOnHdd(List<LibGame> games, IReadOnlyDictionary<string, string> mediaByLetter, Func<string, long> free)
    {
        static string? Letter(string dir) => dir.Length >= 2 && dir[1] == ':' && char.IsLetter(dir[0]) ? char.ToUpperInvariant(dir[0]).ToString() : null;
        string Media(LibGame g) => Letter(g.InstallDir) is { } l && mediaByLetter.TryGetValue(l, out var m) ? m : "";

        var ssd = mediaByLetter.Where(x => x.Value == "SSD").Select(x => (Letter: x.Key, Free: free(x.Key))).Where(x => x.Free >= 0)
                               .OrderByDescending(x => x.Free).FirstOrDefault();
        if (ssd.Letter == null || games.Count == 0) yield break;

        var hdd = games.Where(g => Media(g) == "HDD").OrderBy(g => g.Name, StringComparer.CurrentCulture).ToList();
        if (hdd.Count == 0)
        {
            int onSsd = games.Count(g => Media(g) == "SSD");
            if (onSsd > 0) yield return new(true, "Jogos no SSD", onSsd == 1 ? "O jogo encontrado está no SSD." : $"Os {onSsd} jogos encontrados estão no SSD.");
            yield break;
        }

        string names = string.Join(", ", hdd.Take(6).Select(g => g.Name)) + (hdd.Count > 6 ? $" e mais {hdd.Count - 6}" : "");
        var how = new List<string>();
        if (hdd.Any(g => g.IsSteam))
            how.Add("Steam: em Configurações → Armazenamento, adicione uma unidade no SSD; depois, na mesma tela, escolha o HD, marque os jogos e clique em Mover.");
        foreach (var store in hdd.Where(g => !g.IsSteam).Select(g => g.Store).Distinct().OrderBy(s => s))
            how.Add(store == "Manual"
                ? "Jogos adicionados à mão: copie a pasta para o SSD e adicione o jogo de novo."
                : $"{store}: não tem botão de mover; desinstale e instale de novo escolhendo uma pasta no SSD.");
        yield return new(false, hdd.Count == 1 ? "1 jogo no HD" : $"{hdd.Count} jogos no HD",
            $"No HD o jogo carrega bem mais devagar e pode engasgar quando carrega partes do mapa. No HD: {names}. " +
            $"O SSD ({ssd.Letter}:) tem {ssd.Free / 1073741824.0:0} GB livres; confira se cabe antes de mover. " + string.Join(" ", how));
    }

    private static CheckFinding SystemDisk()
    {
        var c = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
        double free = (double)c.AvailableFreeSpace / c.TotalSize;
        string txt = $"{c.AvailableFreeSpace / 1073741824.0:0} GB livres de {c.TotalSize / 1073741824.0:0} GB ({free:P0}).";
        return free < 0.10
            ? new(false, $"Disco {c.Name.TrimEnd('\\')} quase cheio", txt + " Abaixo de 10% o Windows fica lento e as atualizações falham. Libere espaço.") { FixLabel = "LIMPAR DISCO", Fix = "uri:ms-settings:storagesense" }
            : new(true, $"Espaço livre no disco {c.Name.TrimEnd('\\')}", txt);
    }

    // ------------------------------------------------------------------ monitores (user32)

    public static List<DisplayInfo> DisplayInfo()
    {
        var list = new List<DisplayInfo>();
        var dev = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
        for (uint i = 0; EnumDisplayDevices(null, i, ref dev, 0); i++, dev.cb = Marshal.SizeOf<DISPLAY_DEVICE>())
        {
            if ((dev.StateFlags & AttachedToDesktop) == 0) continue;
            var cur = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };
            if (!EnumDisplaySettings(dev.DeviceName, EnumCurrentSettings, ref cur)) continue;
            var rates = new SortedSet<int> { cur.dmDisplayFrequency };
            var m = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };
            for (int n = 0; EnumDisplaySettings(dev.DeviceName, n, ref m); n++)
                if (m.dmPelsWidth == cur.dmPelsWidth && m.dmPelsHeight == cur.dmPelsHeight && m.dmDisplayFrequency > 1) // 0 e 1 = "padrão do hardware"
                    rates.Add(m.dmDisplayFrequency);
            list.Add(new(dev.DeviceString, cur.dmPelsWidth, cur.dmPelsHeight, cur.dmDisplayFrequency, rates.Max, dev.DeviceName, rates.Reverse().ToArray()));
        }
        return list;
    }

    /// <summary>Troca só a taxa de atualização do monitor, mantendo a resolução. null = deu certo; senão, o motivo.</summary>
    public static string? SetRefresh(string device, int hz)
    {
        var cur = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };
        if (!EnumDisplaySettings(device, EnumCurrentSettings, ref cur)) return "monitor não encontrado";
        cur.dmDisplayFrequency = hz;
        cur.dmFields = DmPelsWidth | DmPelsHeight | DmDisplayFrequency;
        int r = ChangeDisplaySettingsEx(device, ref cur, IntPtr.Zero, CdsUpdateRegistry, IntPtr.Zero);
        return r switch { 0 => null, 1 => "o Windows pede reiniciar para aplicar", -2 => "o monitor não aceita essa taxa", _ => $"o Windows recusou (código {r})" };
    }

    private const int DmPelsWidth = 0x80000, DmPelsHeight = 0x100000, DmDisplayFrequency = 0x400000, CdsUpdateRegistry = 0x1;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettingsEx(string deviceName, ref DEVMODE devMode, IntPtr hwnd, int flags, IntPtr lParam);

    private const int EnumCurrentSettings = -1;
    private const int AttachedToDesktop = 0x1;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevices(string? lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }
}
