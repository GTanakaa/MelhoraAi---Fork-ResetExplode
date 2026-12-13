using ResetExplode;

namespace Testes;

internal static class Chipset
{
    public static void Run()
    {
        var progs = new List<(string, string)> { ("AMD_Chipset_Drivers", "8.09.28.1124"), ("AMD Chipset Software", "8.09.28.1124"), ("AMD PSP Driver", "5.40.0.0"),
                                                 ("Intel(R) Chipset Device Software", "10.1.19913.8607") };
        T.Assert(DriverManager.InstalledChipset(progs, "AMD") == "8.09.28.1124");
        T.Assert(DriverManager.InstalledChipset(progs, "Intel") == "10.1.19913.8607");
        T.Assert(DriverManager.InstalledChipset(new List<(string, string)> { ("AMD PSP Driver", "5.40") }, "AMD") == null && DriverManager.InstalledChipset(progs, "") == null);

        T.Assert(DriverManager.AmdChipsetUrl("x href=\"https://drivers.amd.com/drivers/amd_chipset_software_8.11.26.148.exe\" y") == "https://drivers.amd.com/drivers/amd_chipset_software_8.11.26.148.exe");
        T.Assert(DriverManager.AmdChipsetUrl("https://drivers.amd.com/drivers/whql-amd-software-adrenalin-edition-25.1.1.exe") == null);
        T.Assert(DriverManager.AmdChipsetUrl("https://evil.example/drivers.amd.com/drivers/amd_chipset_software_9.0.exe") == null, "só o servidor da AMD");

        T.Assert(DriverManager.IsNewer("8.11.26.148", "8.09.28.1124") && !DriverManager.IsNewer("8.09.28.1124", "8.11.26.148") && !DriverManager.IsNewer("8.11.26.148", "8.11.26.148"));
        T.Assert(!DriverManager.IsNewer("lixo", "1.0"));

        T.Assert(DriverManager.AmdChipsetText("8.09.28.1124", "8.11.26.148").StartsWith("Chipset AMD 8.09.28.1124 instalado; a AMD já tem o 8.11.26.148."));
        T.Assert(DriverManager.AmdChipsetText("8.11.26.148", "8.11.26.148") == "Chipset AMD em dia (8.11.26.148).");
        T.Assert(DriverManager.AmdChipsetText("", "8.11.26.148").StartsWith("O driver de chipset da AMD não está instalado."));
        T.Assert(DriverManager.AmdChipsetText("8.09", "").Contains("Não deu para consultar"));
    }
}
