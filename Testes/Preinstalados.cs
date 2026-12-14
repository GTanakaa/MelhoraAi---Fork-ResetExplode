using ResetExplode;

namespace Testes;

internal static class Preinstalados
{
    public static void Run()
    {
        // Nunca oferecidos: jogos, loja, sistema, Paint normal, Teams de trabalho, ajuda usada pelas soluções de problemas.
        foreach (var p in new[] { "Microsoft.GamingApp", "Microsoft.XboxGamingOverlay", "Microsoft.Xbox.TCUI", "Microsoft.XboxIdentityProvider",
                                  "Microsoft.WindowsStore", "Microsoft.StorePurchaseApp", "Microsoft.Windows.Photos", "Microsoft.WindowsCalculator",
                                  "Microsoft.Paint", "MSTeams", "Microsoft.GetHelp", "Microsoft.DesktopAppInstaller", "NVIDIACorp.NVIDIAControlPanel",
                                  "AdvancedMicroDevicesInc-2.AMDRadeonSoftware", "RealtekSemiconductorCorp.RealtekAudioControl", "Microsoft.ZuneMusic",
                                  "MicrosoftCorporationII.MicrosoftFamily", "MicrosoftCorporationII.QuickAssist", "king.com.", "Microsoft.SecHealthUI" })
            T.Assert(PreinstalledApps.Match(p) == null, p);
        T.Assert(PreinstalledApps.Match("Microsoft.MSPaint")?.Name == "Paint 3D", "Paint 3D");
        T.Assert(PreinstalledApps.Match("king.com.CandyCrushSodaSaga")?.Name == "Candy Crush Soda Saga", "King");
        T.Assert(PreinstalledApps.Safe.Select(s => s.Package.ToLowerInvariant()).Distinct().Count() == PreinstalledApps.Safe.Length, "sem repetidos");

        string ps = string.Join("\n", new[]
        {
            "Microsoft.BingNews|Microsoft.BingNews_4.55.62231.0_x64__8wekyb3d8bbwe|False|False",
            "Microsoft.BingNews|Microsoft.BingNews_4.55.62231.0_arm64__8wekyb3d8bbwe|False|False",
            "Microsoft.GamingApp|Microsoft.GamingApp_2410.1001.21.0_x64__8wekyb3d8bbwe|False|False",
            "Microsoft.YourPhone|Microsoft.YourPhone_1.24.0.0_x64__8wekyb3d8bbwe|False|True",       // NonRemovable
            "Microsoft.People|Microsoft.People_10.2.0.0_x64__8wekyb3d8bbwe|True|False",             // framework
            "Clipchamp.Clipchamp|Clipchamp.Clipchamp_1.0.0.0_neutral_~_yxz26nhyzhsrt|False|",        // NonRemovable vazio (Windows 10)
            "Microsoft.Todos|Microsoft.Todos_2.1.0.0_x64__8wekyb3d8bbwe'; Remove-Item C:\\ -Recurse #|False|False", // injeção
            "Microsoft.WindowsMaps|Microsoft.BingNews_4.55.62231.0_x64__8wekyb3d8bbwe|False|False",  // nome e pacote não batem
            "lixo",
        });
        var rows = PreinstalledApps.Parse(ps.Replace("\n", "\r\n"));
        T.Assert(rows.Count == 2, string.Join(", ", rows.Select(r => r.Name)));
        T.Assert(rows.Any(r => r.Name == "Notícias" && r.FullNames.Count == 2), "duas arquiteturas do mesmo app");
        T.Assert(rows.Any(r => r.Name == "Clipchamp"), "Windows 10");
        T.Assert(rows.All(r => !r.Selected && !r.Removed), "nada marcado sozinho");
        T.Assert(PreinstalledApps.StoreSearch(PreinstalledApps.Match("Microsoft.BingWeather")!) == "ms-windows-store://search/?query=Clima", "busca na Store");
        T.Assert(PreinstalledApps.RemoveAsync(new PreinstalledRow { Info = PreinstalledApps.Safe[0], FullNames = { "x'; Remove-Item C:\\" } }).Result != null, "remoção recusa nome estranho");
    }
}
