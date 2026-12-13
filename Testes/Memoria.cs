using System.Diagnostics;
using System.IO;
using ResetExplode;

namespace Testes;

internal static class Memoria
{
    public static void Run()
    {
        T.Assert(RamCheck.ChannelOf("P0 CHANNEL A", "DIMM 1") == "A");
        T.Assert(RamCheck.ChannelOf("BANK 0", "ChannelB-DIMM1") == "B");
        T.Assert(RamCheck.ChannelOf("BANK 0", "DIMM 1") == null);
        RamModule M(string? ch, string part, double gb = 16, int max = 3200, int mhz = 3200, int type = 26) => new("DIMM", ch, "X", part, gb, max, mhz, type);
        CheckFinding? Get(List<CheckFinding> f, string t) => f.FirstOrDefault(x => x.Title.StartsWith(t));
        var good = RamCheck.Check([M("A", "K1"), M("B", "K1")]);
        T.Assert(Get(good, "Dual channel")?.Ok == true && Get(good, "Pentes iguais")?.Ok == true && Get(good, "Memória acima")?.Ok == true);
        T.Assert(good.All(x => x.Ok != false));
        // O caso real deste PC: XMP ligado, 3200 MHz, pentes diferentes -> não pode acusar XMP desligado
        var mine = RamCheck.Check([M("A", "VMA45UH"), M("B", "AX4U3200")]);
        T.Assert(Get(mine, "XMP") == null && Get(mine, "Memória acima")?.Ok == true);
        T.Assert(Get(mine, "Pentes de modelos")?.Fix == "nav:NavStress");
        T.Assert(Get(RamCheck.Check([M("A", "K1", mhz: 2666, max: 2666), M("B", "K1", mhz: 2666, max: 2666)]), "XMP/EXPO provavelmente desligado") is { Ok: false, Fix: "bios:xmp" });
        T.Assert(Get(RamCheck.Check([M("A", "K1", mhz: 4800, max: 4800, type: 34), M("B", "K1", mhz: 4800, max: 4800, type: 34)]), "XMP/EXPO provavelmente desligado")?.Ok == false);
        T.Assert(Get(RamCheck.Check([M("A", "K1", mhz: 6000, max: 6000, type: 34), M("B", "K1", mhz: 6000, max: 6000, type: 34)]), "Memória acima")?.Ok == true);
        T.Assert(Get(RamCheck.Check([M("A", "K1", type: 0), M("B", "K1", type: 0)]), "XMP") == null && Get(RamCheck.Check([M("A", "K1", type: 0)]), "Memória acima") == null); // tipo desconhecido: não opina
        T.Assert(Get(RamCheck.Check([M("A", "K1"), M("A", "K1")]), "Pentes no mesmo canal")?.Ok == false);
        T.Assert(Get(RamCheck.Check([M("A", "K1")]), "Canal único")?.Ok == false);
        T.Assert(Get(RamCheck.Check([M("A", "K1", 8), M("B", "K1", 16)]), "Capacidades")?.Ok == false);
        T.Assert(Get(RamCheck.Check([M("A", "K1", mhz: 2133), M("B", "K1", mhz: 2133)]), "Memória abaixo")?.Fix == "bios:xmp");
        T.Assert(RamCheck.Check([]).Single().Ok == null);
        T.Assert(RamCheck.BiosGuide("xmp", "ASRock").Contains("OC Tweaker") && RamCheck.BiosGuide("rebar", "ASUSTeK COMPUTER INC.").Contains("PCI Subsystem"));
        T.Assert(RamCheck.BiosGuide("xmp", "Fabricante X").Contains("procure"));
        // Memória virtual
        T.Assert(RamCheck.RecommendedPageFileGb(8, 6) == 12 && RamCheck.RecommendedPageFileGb(16, 10) == 16 && RamCheck.RecommendedPageFileGb(32, 20) == 8 && RamCheck.RecommendedPageFileGb(64, 20) == 8);
        T.Assert(RamCheck.RecommendedPageFileGb(16, 30) == 16 && RamCheck.RecommendedPageFileGb(8, 22) == 16); // pico alto puxa para cima
        List<(string, uint, uint)> none = [];
        var off = RamCheck.PageFile(new(false, none, 0, 16, 10, 16));
        T.Assert(off.Ok == false && off.Title.Contains("desligada") && off.Fix == "pagefile:auto");
        var small = RamCheck.PageFile(new(false, [(@"C:\pagefile.sys", 2048u, 2048u)], 2048, 16, 10, 18));
        T.Assert(small.Ok == false && small.Title.Contains("pequena") && small.HasFix);
        var bigManual = RamCheck.PageFile(new(false, [(@"C:\pagefile.sys", 16384u, 24576u)], 16384, 16, 10, 32));
        T.Assert(bigManual.Ok == null && bigManual.HasFix);
        var sysPerFile = RamCheck.PageFile(new(false, [(@"C:\pagefile.sys", 0u, 0u)], 4096, 16, 10, 20));
        T.Assert(sysPerFile.Ok == true && !sysPerFile.HasFix);
        var autoOk = RamCheck.PageFile(new(true, none, 9216, 32, 15, 41));
        T.Assert(autoOk.Ok == true && !autoOk.HasFix && autoOk.Detail.Contains("9 GB") && autoOk.Detail.Contains("mínimo indicado é 8 GB"));
        var fullAuto = RamCheck.PageFile(new(true, none, 4096, 8, 11.5, 12));
        T.Assert(fullAuto.Ok == false && fullAuto.Title.Contains("limite") && !fullAuto.HasFix);
        var fullManual = RamCheck.PageFile(new(false, [(@"C:\pagefile.sys", 1024u, 1024u)], 1024, 8, 8.8, 9));
        T.Assert(fullManual.Title.Contains("limite") && fullManual.HasFix);
    }
}
