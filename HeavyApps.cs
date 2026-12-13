using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ResetExplode;

/// <summary>Uma leitura de um processo (tempos e bytes acumulados desde que ele abriu).</summary>
public readonly record struct ProcSample(int Pid, string Name, int Session, long CpuTime100ns, long IoBytes, long MemBytes);

/// <summary>Um programa (processos com o mesmo nome somados) e quanto ele pesou durante a medição.</summary>
public sealed class HeavyApp
{
    public string Name { get; init; } = "";          // nome do .exe sem extensão
    public string Title { get; set; } = "";
    public string Explain { get; set; } = "";
    public double CpuPct { get; init; }               // % do processador inteiro (todos os núcleos)
    public double IoMBs { get; init; }                // leitura + gravação, MB/s
    public long MemBytes { get; init; }
    public int Count { get; init; }
    public bool CanClose { get; init; }
    public StartupEntry? Startup { get; set; }        // abre com o Windows (e está ligado)

    public bool Heavy => CpuPct >= 15 || IoMBs >= 20 || MemBytes >= 2L << 30;
    public string CpuText => $"{CpuPct:0}%";
    public string IoText => IoMBs >= 0.1 ? $"{IoMBs:0.#} MB/s" : "—";
    public string MemText => MemBytes >= 1L << 30 ? $"{MemBytes / 1073741824.0:0.0} GB" : $"{MemBytes / 1048576.0:0} MB";
    public string Detail => (Count > 1 ? $"{Count} processos · " : "") + Explain;
    public bool CanDisableStartup => Startup != null;
}

/// <summary>"O que está pesando agora": mede todos os processos duas vezes e mostra quem mais gastou no intervalo.</summary>
public static class HeavyApps
{
    /// <summary>Explicações em português dos programas que mais aparecem. Chave = nome do .exe sem extensão.</summary>
    private static readonly Dictionary<string, string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MsMpEng"] = "Antivírus do Windows verificando arquivos. Não dá para fechar: deixe terminar.",
        ["MpDefenderCoreService"] = "Antivírus do Windows. Não dá para fechar: deixe terminar.",
        ["TiWorker"] = "Windows Update instalando atualizações. Deixe terminar ou reinicie o PC.",
        ["TrustedInstaller"] = "Windows Update instalando atualizações. Deixe terminar ou reinicie o PC.",
        ["MoUsoCoreWorker"] = "Windows Update procurando ou baixando atualizações.",
        ["wuauclt"] = "Windows Update procurando ou baixando atualizações.",
        ["SearchIndexer"] = "Busca do Windows catalogando arquivos. Costuma acalmar sozinha depois de um tempo.",
        ["SearchProtocolHost"] = "Busca do Windows catalogando arquivos.",
        ["svchost"] = "Serviços do Windows agrupados. Se pesar sempre, costuma ser o Windows Update ou a busca.",
        ["System"] = "Núcleo do Windows e drivers. Uso alto e constante aqui costuma ser driver com problema.",
        ["dwm"] = "Desenha as janelas do Windows. Sobe com vários monitores ou taxa de atualização alta.",
        ["Memory Compression"] = "Compressão de memória do Windows. Muita memória aqui é sinal de RAM quase cheia.",
        ["Registry"] = "Registro do Windows.",
        ["avp"] = "Antivírus Kaspersky. Não dá para fechar por aqui: se pesar muito, veja se há verificação agendada.",
        ["ekrn"] = "Antivírus ESET. Não dá para fechar por aqui.",
        ["AvastSvc"] = "Antivírus Avast. Não dá para fechar por aqui.",
        ["AvastUI"] = "Janela do antivírus Avast.",
        ["mcshield"] = "Antivírus McAfee. Não dá para fechar por aqui.",
        ["RobloxPlayerBeta"] = "Roblox aberto.",
        ["WmiPrvSE"] = "Consultas de informação do sistema, geralmente feitas por programas de monitoramento.",
        ["audiodg"] = "Som do Windows. Uso alto costuma vir de efeitos de áudio do driver.",
        ["explorer"] = "Área de trabalho e pastas do Windows.",
        ["chrome"] = "Navegador Google Chrome: cada aba e extensão é um processo. Feche as abas que não usa.",
        ["msedge"] = "Navegador Microsoft Edge: cada aba e extensão é um processo. Ele também fica aberto em segundo plano.",
        ["firefox"] = "Navegador Firefox: cada aba é um processo. Feche as abas que não usa.",
        ["opera"] = "Navegador Opera: cada aba e extensão é um processo.",
        ["brave"] = "Navegador Brave: cada aba e extensão é um processo.",
        ["Discord"] = "Discord. Em jogos, a sobreposição (overlay) e a aceleração por hardware pesam.",
        ["steamwebhelper"] = "Telas da Steam (loja e biblioteca). Minimizar a Steam alivia.",
        ["steam"] = "Steam. Pesa quando está baixando ou atualizando jogos.",
        ["EpicGamesLauncher"] = "Epic Games. Pesa quando está baixando ou atualizando jogos.",
        ["EpicWebHelper"] = "Telas da Epic Games.",
        ["Battle.net"] = "Battle.net. Pesa quando está baixando ou atualizando jogos.",
        ["EADesktop"] = "EA app. Pesa quando está baixando ou atualizando jogos.",
        ["OneDrive"] = "OneDrive sincronizando arquivos com a nuvem.",
        ["GoogleDriveFS"] = "Google Drive sincronizando arquivos.",
        ["Dropbox"] = "Dropbox sincronizando arquivos.",
        ["ms-teams"] = "Microsoft Teams.",
        ["Spotify"] = "Spotify.",
        ["WhatsApp"] = "WhatsApp.",
        ["obs64"] = "OBS gravando ou transmitindo.",
        ["Widgets"] = "Widgets do Windows (notícias e clima).",
        ["PhoneExperienceHost"] = "Vincular ao Celular.",
        ["OfficeClickToRun"] = "Atualizador do Office.",
        ["NVIDIA Overlay"] = "Sobreposição da NVIDIA (gravação e filtros). Desligue no app da NVIDIA se não usar.",
        ["NVIDIA Share"] = "Sobreposição da NVIDIA (gravação e filtros).",
        ["RadeonSoftware"] = "Painel da AMD (Adrenalin).",
        ["AMDRSServ"] = "Gravação e filtros da AMD (ReLive).",
    };

    /// <summary>Mede por <paramref name="window"/> e devolve os programas que mais pesaram, do mais pesado para o mais leve.</summary>
    public static (List<HeavyApp> Apps, double TotalCpu) Measure(TimeSpan window, int top = 8)
    {
        var a = Snapshot(); var sw = Stopwatch.StartNew();
        Thread.Sleep(window);
        var b = Snapshot(); double secs = sw.Elapsed.TotalSeconds;
        int session = Process.GetCurrentProcess().SessionId;
        var list = Rank(a, b, secs, Environment.ProcessorCount, session, top);
        foreach (var h in list) Describe(h, b.FirstOrDefault(s => s.Name.Equals(h.Name, StringComparison.OrdinalIgnoreCase)).Pid);
        return (list, TotalCpu(a, b, secs, Environment.ProcessorCount));
    }

    /// <summary>Diferença entre duas leituras, somada por nome de programa. Só entra quem gastou algo de verdade.</summary>
    public static List<HeavyApp> Rank(IReadOnlyList<ProcSample> before, IReadOnlyList<ProcSample> after, double seconds, int cores, int mySession, int top)
    {
        var old = before.ToDictionary(s => s.Pid);
        var rows = new List<(string Name, double Cpu, double Io, long Mem, bool Mine)>();
        foreach (var s in after)
        {
            if (s.Pid == 0 || s.Pid == Environment.ProcessId) continue;
            double cpu = 0, io = 0;
            // abriu no meio da medição (ou o número foi reaproveitado): sem leitura anterior, o acumulado desde que abriu distorceria
            if (old.TryGetValue(s.Pid, out var o) && o.Name == s.Name)
            {
                cpu = Math.Max(0, s.CpuTime100ns - o.CpuTime100ns) / (seconds * 1e7 * cores) * 100;
                io = Math.Max(0, s.IoBytes - o.IoBytes) / seconds / 1048576;
            }
            rows.Add((s.Name, cpu, io, s.MemBytes, s.Session == mySession));
        }
        return rows.GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new HeavyApp
            {
                Name = g.Key, Title = g.Key, Count = g.Count(),
                CpuPct = g.Sum(r => r.Cpu), IoMBs = g.Sum(r => r.Io), MemBytes = g.Sum(r => r.Mem),
                CanClose = g.All(r => r.Mine) && !Optimizer.Protected.Contains(g.Key),
            })
            // peso: 1 ponto por % de processador, 2 por MB/s de leitura/gravação, 4 por GB de memória
            .Select(h => (h, score: h.CpuPct + h.IoMBs * 2 + h.MemBytes / 1073741824.0 * 4))
            .Where(x => x.score >= 1)
            .OrderByDescending(x => x.score).Take(top).Select(x => x.h).ToList();
    }

    /// <summary>
    /// Fecha um programa. Com janela: pede para fechar, como clicar no X (os processos auxiliares saem junto), sem forçar,
    /// para não perder nada não salvo. Sem janela nenhuma (segundo plano): encerra. Devolve se fechou em até 4 s.
    /// </summary>
    public static bool Close(string name)
    {
        var procs = Process.GetProcessesByName(name);
        static IntPtr Win(Process p) { try { return p.MainWindowHandle; } catch { return IntPtr.Zero; } }
        bool windowed = procs.Any(p => Win(p) != IntPtr.Zero);
        foreach (var p in procs)
            try { if (!windowed) p.Kill(); else if (Win(p) != IntPtr.Zero) p.CloseMainWindow(); } catch { }
            finally { p.Dispose(); }
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < 4)
        {
            var left = Process.GetProcessesByName(name);
            foreach (var p in left) p.Dispose();
            if (left.Length == 0) return true;
            Thread.Sleep(200);
        }
        return false;
    }

    /// <summary>Resumo em uma linha: quanto do PC está em uso e quem mais pesa.</summary>
    public static string Summary(List<HeavyApp> list, double totalCpuPct)
    {
        var heavy = list.Where(h => h.Heavy).ToList();
        string cpu = $"Processador {totalCpuPct:0}% em uso.";
        if (heavy.Count == 0) return cpu + " Nada pesando de verdade agora: se o PC está lento, o problema deve estar em outro lugar (veja o Checkup).";
        return cpu + " Pesando: " + string.Join(", ", heavy.Select(h => h.Title)) + ".";
    }

    public static string? ExplainOf(string name) => Known.GetValueOrDefault(name);

    private static void Describe(HeavyApp h, int pid)
    {
        string? desc = null, company = null;
        try
        {
            using var p = Process.GetProcessById(pid);
            var v = p.MainModule?.FileVersionInfo;
            desc = v?.FileDescription; company = v?.CompanyName;
        }
        catch { } // protegido pelo Windows ou já fechou
        if (!string.IsNullOrWhiteSpace(desc)) h.Title = desc!.Trim();
        h.Explain = Known.GetValueOrDefault(h.Name)
                    ?? (!string.IsNullOrWhiteSpace(company) ? $"{h.Name}.exe, de {company!.Trim()}."
                        : "Protegido pelo Windows (sistema ou antivírus): não dá para ver de quem é.");
    }

    // ---------------- leitura de todos os processos de uma vez (como o Gerenciador de Tarefas) ----------------

    // SYSTEM_PROCESS_INFORMATION: o layout sequencial segue o do Windows em 64 e 32 bits (os campos de ponteiro mudam de tamanho)
    [StructLayout(LayoutKind.Sequential)]
    internal struct SpInfo
    {
        public uint NextEntryOffset, NumberOfThreads;
        public long WorkingSetPrivateSize;
        public uint HardFaultCount, NumberOfThreadsHighWatermark;
        public ulong CycleTime;
        public long CreateTime, UserTime, KernelTime;
        public ushort NameLength, NameMaxLength;
        public IntPtr NameBuffer;
        public int BasePriority;
        public IntPtr UniqueProcessId, InheritedFromUniqueProcessId;
        public uint HandleCount, SessionId;
        public UIntPtr UniqueProcessKey, PeakVirtualSize, VirtualSize;
        public uint PageFaultCount;
        public UIntPtr PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage,
                       QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage, PrivatePageCount;
        public long ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [DllImport("ntdll.dll")] private static extern int NtQuerySystemInformation(int cls, IntPtr buffer, int length, out int returned);

    /// <summary>Uma chamada só ao Windows para todos os processos: não abre nenhum, então funciona também com os protegidos.</summary>
    public static List<ProcSample> Snapshot()
    {
        int size = 1 << 20;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                int st = NtQuerySystemInformation(5 /* SystemProcessInformation */, buf, size, out int needed);
                if (st == unchecked((int)0xC0000004)) { size = Math.Max(size * 2, needed + 65536); continue; } // buffer pequeno
                if (st != 0) throw new InvalidOperationException($"NtQuerySystemInformation 0x{st:X8}");
                var list = new List<ProcSample>(400);
                for (IntPtr p = buf; ;)
                {
                    var e = Marshal.PtrToStructure<SpInfo>(p);
                    int pid = (int)e.UniqueProcessId;
                    string name = pid == 0 ? "Idle" : e.NameBuffer == IntPtr.Zero ? "" : Marshal.PtrToStringUni(e.NameBuffer, e.NameLength / 2);
                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
                    list.Add(new ProcSample(pid, name, (int)e.SessionId, e.UserTime + e.KernelTime,
                                            e.ReadTransferCount + e.WriteTransferCount, (long)(ulong)e.WorkingSetSize));
                    if (e.NextEntryOffset == 0) break;
                    p += (int)e.NextEntryOffset;
                }
                return list;
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        throw new InvalidOperationException("lista de processos grande demais");
    }

    /// <summary>% do processador inteiro em uso entre duas leituras (tudo menos o processo ocioso).</summary>
    public static double TotalCpu(IReadOnlyList<ProcSample> before, IReadOnlyList<ProcSample> after, double seconds, int cores)
    {
        long idle(IReadOnlyList<ProcSample> l) => l.Where(s => s.Pid == 0).Sum(s => s.CpuTime100ns);
        double idlePct = (idle(after) - idle(before)) / (seconds * 1e7 * cores) * 100;
        return Math.Clamp(100 - idlePct, 0, 100);
    }
}
