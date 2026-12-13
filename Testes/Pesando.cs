using System.Diagnostics;
using System.Runtime.InteropServices;
using ResetExplode;

namespace Testes;

internal static class Pesando
{
    public static void Run()
    {
        // layout do Windows (64 bits): se um campo sair do lugar, todos os números viram lixo
        if (IntPtr.Size == 8)
        {
            T.Assert(Marshal.SizeOf<HeavyApps.SpInfo>() == 0x100, "tamanho " + Marshal.SizeOf<HeavyApps.SpInfo>());
            T.Assert((int)Marshal.OffsetOf<HeavyApps.SpInfo>("UniqueProcessId") == 0x50 && (int)Marshal.OffsetOf<HeavyApps.SpInfo>("SessionId") == 0x64);
            T.Assert((int)Marshal.OffsetOf<HeavyApps.SpInfo>("WorkingSetSize") == 0x90 && (int)Marshal.OffsetOf<HeavyApps.SpInfo>("ReadTransferCount") == 0xE8);
        }

        // a leitura única bate com a lista do .NET (nomes e sessão do próprio processo)
        var snap = HeavyApps.Snapshot();
        var me = snap.Single(s => s.Pid == Environment.ProcessId);
        using (var self = Process.GetCurrentProcess())
            T.Assert(me.Name.Equals(self.ProcessName, StringComparison.OrdinalIgnoreCase) && me.Session == self.SessionId && me.MemBytes > 1 << 20 && me.CpuTime100ns > 0, me.ToString());
        var dotnet = Process.GetProcesses().ToDictionary(p => p.Id, p => p.ProcessName);
        int same = snap.Count(s => dotnet.TryGetValue(s.Pid, out var n) && n.Equals(s.Name, StringComparison.OrdinalIgnoreCase));
        T.Assert(same > snap.Count * 0.9, $"{same} de {snap.Count}");

        // contas com leituras inventadas: 2 s, 4 núcleos
        var a = new List<ProcSample> { new(0, "Idle", 0, 0, 0, 0), new(10, "chrome", 1, 0, 0, 500 << 20), new(11, "chrome", 1, 0, 0, 300 << 20),
                                       new(20, "MsMpEng", 0, 0, 0, 200 << 20), new(30, "leve", 1, 0, 0, 1 << 20), new(40, "velho", 1, 0, 0, 0),
                                       new(Environment.ProcessId, "MelhoraAi", 1, 0, 0, 0) };
        var b = new List<ProcSample> { new(0, "Idle", 0, 4_0000000, 0, 0),
                                       new(10, "chrome", 1, 1_6000000, 0, 600 << 20), new(11, "chrome", 1, 8000000, 40L << 20, 400 << 20), // 24% e 20 MB/s
                                       new(20, "MsMpEng", 0, 8000000, 0, 200 << 20),                                                      // 10%, outra sessão
                                       new(30, "leve", 1, 1000, 0, 1 << 20),                                                              // quase nada: some
                                       new(40, "outro", 1, 9_0000000, 0, 0),                                                              // número reaproveitado: não conta
                                       new(50, "novo", 1, 9_0000000, 0, 0),                                                               // abriu no meio
                                       new(Environment.ProcessId, "MelhoraAi", 1, 9_0000000, 0, 0) };                                     // o próprio app fica fora
        var r = HeavyApps.Rank(a, b, 2, 4, 1, 8);
        T.Assert(string.Join(",", r.Select(h => h.Name)) == "chrome,MsMpEng", string.Join(",", r.Select(h => h.Name)));
        T.Assert(Math.Abs(r[0].CpuPct - 30) < 0.01 && Math.Abs(r[0].IoMBs - 20) < 0.01 && r[0].Count == 2 && r[0].MemBytes == 1000L << 20 && r[0].Heavy && r[0].CanClose);
        T.Assert(Math.Abs(r[1].CpuPct - 10) < 0.01 && !r[1].CanClose && !r[1].Heavy, "antivírus é de outra sessão: não fecha");
        T.Assert(Math.Abs(HeavyApps.TotalCpu(a, b, 2, 4) - 50) < 0.01);
        T.Assert(HeavyApps.Summary(r, 50) == "Processador 50% em uso. Pesando: chrome.");
        T.Assert(HeavyApps.Summary(r.Skip(1).ToList(), 12).Contains("Nada pesando"));
        T.Assert(HeavyApps.ExplainOf("msmpeng")!.StartsWith("Antivírus"));

        // medição de verdade: um processo girando um núcleo deve aparecer com ~100%/núcleos
        using var busy = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -Command \"while($true){}\"") { CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            Thread.Sleep(1500);
            double one = 100.0 / Environment.ProcessorCount;
            List<HeavyApp> apps; double total; HeavyApp? ps; int tries = 0;
            do // até 3 medições: outro programa pesado no momento pode tirar o teste da lista dos mais pesados
            {
                (apps, total) = HeavyApps.Measure(TimeSpan.FromSeconds(2), top: 1000); // sem corte: compilação em segundo plano lota os 8 primeiros
                ps = apps.FirstOrDefault(h => h.Name.Equals("powershell", StringComparison.OrdinalIgnoreCase));
            } while (++tries < 3 && !(ps != null && ps.CpuPct > one * 0.6 && ps.CpuPct < one * 1.4));
            T.Assert(ps != null && ps.CpuPct > one * 0.6 && ps.CpuPct < one * 1.4, $"powershell {ps?.CpuPct:0.0}% (esperado ~{one:0})");
            T.Assert(total >= ps!.CpuPct * 0.9 && total <= 100, $"total {total:0}");
        }
        finally { busy.Kill(); }
    }
}
