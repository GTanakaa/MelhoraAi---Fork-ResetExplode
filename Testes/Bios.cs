using ResetExplode;

namespace Testes;

internal static class Bios
{
    public static void Run()
    {
        var now = new DateTime(2026, 12, 13);
        T.Assert(DriverManager.BoardPageUrl("MSI", "MAG B650 TOMAHAWK WIFI (MS-7D75)", "AMD") == "https://www.msi.com/Motherboard/MAG-B650-TOMAHAWK-WIFI/support#bios");
        T.Assert(DriverManager.BoardPageUrl("ASRock", "B450M Steel Legend", "AMD") == "https://www.asrock.com/mb/AMD/B450M%20Steel%20Legend/index.asp#BIOS");
        T.Assert(DriverManager.BoardPageUrl("ASRock", "B450M Steel Legend", "") == "https://www.asrock.com/support/index.asp");
        T.Assert(DriverManager.BoardPageUrl("ASUS", "TUF GAMING B650-PLUS WIFI", "AMD") == "https://www.asus.com/searchresult?searchType=support&searchKey=TUF%20GAMING%20B650-PLUS%20WIFI");
        T.Assert(DriverManager.BoardPageUrl("Gigabyte", "B650 AORUS ELITE AX", "AMD") == "https://www.gigabyte.com/search?kw=B650%20AORUS%20ELITE%20AX");
        T.Assert(DriverManager.BoardPageUrl("Dell", "x", "") == "");

        var (o1, t1) = DriverManager.BiosAdvice(new DateTime(2026, 8, 20), now, "AMD");
        T.Assert(!o1 && t1 == "BIOS recente (3 meses). Nada a fazer.", t1);
        var (o2, t2) = DriverManager.BiosAdvice(new DateTime(2025, 12, 14), now, "AMD");
        T.Assert(!o2 && t2.Contains("11 meses"), "11 meses e 29 dias ainda é recente");
        var (o3, t3) = DriverManager.BiosAdvice(new DateTime(2025, 12, 13), now, "AMD");
        T.Assert(o3 && t3.StartsWith("Sua BIOS tem 12 meses.") && t3.Contains("AGESA"), t3);
        var (o4, t4) = DriverManager.BiosAdvice(new DateTime(2023, 3, 1), now, "Intel");
        T.Assert(o4 && t4.StartsWith("Sua BIOS tem 3 anos.") && !t4.Contains("AGESA"), t4);
        T.Assert(DriverManager.BiosAdvice(new DateTime(2026, 12, 1), now, "")!.Text.Contains("menos de 1 mês"));
        T.Assert(!DriverManager.BiosAdvice(null, now, "AMD").Old);
    }
}
