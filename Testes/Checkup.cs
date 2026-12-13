using System.Diagnostics;
using System.IO;
using ResetExplode;

namespace Testes;

internal static class Checkup
{
    public static void Run()
    {
        T.Assert(PerfCheckup.PcieFinding(8, 8).Ok == true && PerfCheckup.PcieFinding(4, 16).Ok == false);
        var d = PerfCheckup.Displays([new("NVIDIA GeForce RTX 4060 Ti", 1920, 1080, 60, 144, @"\\.\DISPLAY1", [144, 120, 60]), new("NVIDIA", 1920, 1080, 144, 144),
                                      new("Parsec Virtual Display Adapter", 1920, 1080, 100, 240), new("AMD", 1920, 1080, 60, 165)]).ToList();
        T.Assert(d[0].Ok == false && d[0].Fix == @"hz:\\.\DISPLAY1" && d[0].FixLabel == "ESCOLHER Hz" && d[1].Ok == true && d[2].Ok == null);
        T.Assert(d[3].Fix!.StartsWith("uri:"), "sem o nome do monitor: abre a tela do Windows");
        T.Assert(PerfCheckup.When("hags", "NVIDIA GeForce RTX 4060 Ti").Contains("Frame Generation"));
        T.Assert(PerfCheckup.When("hags", "NVIDIA GeForce RTX 5070").Contains("Frame Generation"));
        T.Assert(!PerfCheckup.When("hags", "NVIDIA GeForce RTX 3080").Contains("precisa dele"));
        T.Assert(!PerfCheckup.When("hags", "AMD Radeon RX 7800 XT").Contains("precisa dele"));
    }
}
