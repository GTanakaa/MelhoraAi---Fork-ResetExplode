using System.Diagnostics;
using System.IO;
using ResetExplode;

namespace Testes;

internal static class AjusteGpu
{
    public static void Run()
    {
        // Só leitura. Lógica do assistente com casos sintéticos:
        T.Assert(GpuTuneAdvisor.IsGpuModule("nvwgf2umx.dll") && GpuTuneAdvisor.IsGpuModule("amdxx64.dll") && GpuTuneAdvisor.IsGpuModule("D3D12Core.dll"));
        T.Assert(!GpuTuneAdvisor.IsGpuModule("ntdll.dll") && !GpuTuneAdvisor.IsGpuModule("") && !GpuTuneAdvisor.IsGpuModule("game.exe"));
        var nv = new TuneState("NVIDIA GeForce RTX 4060 Ti", "NVIDIA", 0, 0, false, true, false);
        var amd = new TuneState("AMD Radeon RX 9070 XT", "AMD", null, null, false, false, true);
        var tdr = new List<GpuSignal> { new(DateTime.Now, "gpu", "TDR", "") };
        var whea = new List<GpuSignal> { new(DateTime.Now, "cpu", "WHEA", "") };
        var ok = GpuTuneAdvisor.Advise(nv, [], true, true, false);
        T.Assert(ok.Verdict.Contains("estável") && ok.Method[0].Contains("Afterburner") && ok.Reference.StartsWith("RTX 40"));
        var a1 = GpuTuneAdvisor.Advise(nv, tdr, true, false, true);
        T.Assert(a1.Verdict.Contains("causa mais provável é o ajuste") && a1.Steps[0].Contains("memória") && a1.Steps[1].Contains("+12 a +25 mV"));
        var a2 = GpuTuneAdvisor.Advise(amd, tdr, true, false, false);
        T.Assert(a2.Steps[0].Contains("-50 a -80 mV") && a2.Method[0].Contains("Adrenalin") && a2.Reference.StartsWith("RX 9000"));
        var a3 = GpuTuneAdvisor.Advise(nv, whea, true, false, false);
        T.Assert(a3.Verdict.Contains("não é a placa de vídeo") && !a3.Steps.Any(s => s.Contains("+12")));
        var a4 = GpuTuneAdvisor.Advise(nv, tdr, false, false, false);
        T.Assert(a4.Verdict.Contains("sem ajuste") && a4.Steps[0].StartsWith("Driver"));
        T.Assert(GpuTuneAdvisor.Reference("NVIDIA GeForce RTX 3080").StartsWith("RTX 30") && GpuTuneAdvisor.Reference("AMD Radeon RX 7800 XT").StartsWith("RX 7000")
                  && GpuTuneAdvisor.Reference("AMD Radeon RX 6700 XT").StartsWith("RX 6600/6700") && GpuTuneAdvisor.Reference("AMD Radeon RX 6800 XT").StartsWith("RX 6800")
                  && GpuTuneAdvisor.Reference("NVIDIA GeForce RTX 5070").StartsWith("RTX 50") && GpuTuneAdvisor.Reference("Intel Arc A770").StartsWith("Sem referência"));
        // Placa esquentando (caso do amigo: RX 580)
        var rx580 = new TuneState("Radeon RX 580 Series", "AMD", null, null, false, false, true);
        T.Assert(GpuTuneAdvisor.IsPolaris("Radeon RX 580 Series") && GpuTuneAdvisor.IsPolaris("AMD Radeon RX 470") && GpuTuneAdvisor.IsPolaris("RX 590 GME"));
        T.Assert(!GpuTuneAdvisor.IsPolaris("AMD Radeon RX 5700 XT") && !GpuTuneAdvisor.IsPolaris("AMD Radeon RX 6600") && !GpuTuneAdvisor.IsPolaris("NVIDIA GeForce RTX 4060 Ti"));
        var heat = GpuTuneAdvisor.Advise(rx580, [], false, false, false, hot: true);
        T.Assert(heat.Verdict.StartsWith("Placa esquentando") && heat.Steps[1].Contains("Radeon Chill") && heat.Steps[2].Contains("estado 7") && heat.Steps.Last().Contains("thermal pads"));
        T.Assert(heat.Reference.StartsWith("RX 400/500") && heat.Method[1].Contains("tabela de estados"));
        var heatTdr = GpuTuneAdvisor.Advise(rx580, tdr, true, false, false, hot: true);
        T.Assert(heatTdr.Steps[0].StartsWith("Meça") && heatTdr.Steps.Any(x => x.Contains("-50 a -80 mV")) && heatTdr.Verdict.Contains("travamentos"));
        T.Assert(GpuTuneAdvisor.Advise(nv, [], false, false, false, hot: true).Steps[2].Contains("Afterburner"));
        var tools580 = GpuTuneAdvisor.Tools(rx580);
        T.Assert(tools580[0].Name.StartsWith("AMD Software") && tools580[0].Why.Contains("tabela de estados") && tools580[1].Name == "MSI Afterburner");
        var toolsNv = GpuTuneAdvisor.Tools(nv);
        T.Assert(toolsNv.Count == 2 && toolsNv[0].InApp && toolsNv[0].ActionLabel == "ABRIR AQUI");
        T.Assert(!tools580.Any(t => t.InApp));
    }
}
