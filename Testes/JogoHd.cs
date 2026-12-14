using ResetExplode;

namespace Testes;

internal static class JogoHd
{
    public static void Run()
    {
        LibGame G(string store, string name, string dir) => new() { Store = store, Id = name, Name = name, InstallDir = dir };
        var media = new Dictionary<string, string> { ["C"] = "SSD", ["D"] = "HDD", ["E"] = "SSD", ["F"] = "" };
        long Free(string l) => l switch { "C" => 50L << 30, "E" => 400L << 30, "D" => 900L << 30, _ => -1 };
        var games = new List<LibGame>
        {
            G("Steam", "Cyberpunk 2077", @"D:\SteamLibrary\steamapps\common\Cyberpunk 2077"),
            G("Epic Games", "Fortnite", @"d:\Epic\Fortnite"),
            G("Steam", "CS2", @"E:\Steam\steamapps\common\Counter-Strike Global Offensive"),
            G("GOG", "Witcher 3", @"F:\GOG\Witcher 3"),             // tipo desconhecido (USB, RAID): não acusa
            G("Ubisoft Connect", "Rede", @"\\nas\jogos\x"),           // caminho de rede: não acusa
        };
        var f = PerfCheckup.GamesOnHdd(games, media, Free).ToList();
        T.Assert(f.Count == 1 && f[0].Ok == false && f[0].Title == "2 jogos no HD", string.Join(" | ", f.Select(x => x.Title)));
        T.Assert(f[0].Detail.Contains("Cyberpunk 2077, Fortnite") && !f[0].Detail.Contains("CS2") && !f[0].Detail.Contains("Witcher"), f[0].Detail);
        T.Assert(f[0].Detail.Contains("(E:) tem 400 GB livres"), "SSD com mais espaço");
        T.Assert(f[0].Detail.Contains("Armazenamento") && f[0].Detail.Contains("Epic Games: não tem botão de mover") && !f[0].Detail.Contains("GOG:"), "passo a passo só das lojas dos jogos no HD");

        // Sem SSD: não há para onde mover.
        T.Assert(!PerfCheckup.GamesOnHdd(games, new Dictionary<string, string> { ["D"] = "HDD" }, Free).Any(), "sem SSD");
        // Tudo no SSD: um OK.
        var ok = PerfCheckup.GamesOnHdd(games.Skip(2).Take(1).ToList(), media, Free).ToList();
        T.Assert(ok.Count == 1 && ok[0].Ok == true && ok[0].Detail == "O jogo encontrado está no SSD.", "no SSD");
        // Nenhum jogo: nada.
        T.Assert(!PerfCheckup.GamesOnHdd([], media, Free).Any(), "sem jogos");
        // Muitos jogos: lista curta.
        var many = Enumerable.Range(1, 9).Select(i => G("Steam", $"Jogo {i}", @"D:\S\" + i)).ToList();
        var m = PerfCheckup.GamesOnHdd(many, media, Free).Single();
        T.Assert(m.Title == "9 jogos no HD" && m.Detail.Contains("e mais 3") && !m.Detail.Contains("Jogo 7"), m.Detail);
    }
}
