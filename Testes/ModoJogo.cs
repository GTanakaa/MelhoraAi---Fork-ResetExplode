using System.Diagnostics;
using System.IO;
using ResetExplode;

namespace Testes;

internal static class ModoJogo
{
    public static void Run()
    {

        var games = new List<LibGame> {
            new() { Store = "Steam", Id = "730", Name = "Counter-Strike 2", InstallDir = @"D:\Steam\cs2" },
            new() { Store = "Steam", Id = "1", Name = "Sem perfil", InstallDir = @"D:\x" },
            new() { Store = "Steam", Id = "2", Name = "Perfil normal", InstallDir = @"D:\y" },
            new() { Store = "Epic", Id = "f", Name = "Fortnite", InstallDir = @"D:\fn", ExePath = @"D:\fn\FortniteClient.exe" },
            new() { Store = "Steam", Id = "3", Name = "Sem exe", InstallDir = @"D:\z" },
        };
        var profiles = new Dictionary<string, GameProfile> {
            ["Steam:730"] = new() { Priority = "high", HighPerfPlan = true },
            ["Steam:2"] = new() { Priority = "normal" },
            ["Epic:f"] = new() { HighPerfPlan = true },
            ["Steam:3"] = new() { Priority = "above" },
        };
        var t = GameModeWatcher.Targets(games, profiles, g => g.Id == "730" ? @"D:\Steam\cs2\game\bin\win64\cs2.exe" : null);
        T.Assert(t.Count == 2 && t[0].ExeName == "cs2" && t[1].Exe.EndsWith("FortniteClient.exe"), string.Join(",", t));

        // caminho legível e igual → pega; caminho diferente (outro "cs2.exe") → ignora; ilegível (anticheat) → vale o nome
        var run = new List<(int, string)> { (10, "explorer"), (20, "CS2"), (30, "FortniteClient") };
        var paths = new Dictionary<int, string?> { [20] = @"d:\steam\cs2\game\bin\win64\CS2.exe", [30] = null };
        var hit = GameModeWatcher.Pick(run, t, pid => paths.GetValueOrDefault(pid));
        T.Assert(hit is { Pid: 20 } && hit.Value.Target.Game == "Counter-Strike 2");
        paths[20] = @"C:\outro\cs2.exe";
        hit = GameModeWatcher.Pick(run, t, pid => paths.GetValueOrDefault(pid));
        T.Assert(hit is { Pid: 30 });
        T.Assert(GameModeWatcher.Pick(new List<(int, string)> { (1, "notepad") }, t, _ => null) == null);

        T.Assert(GameModeWatcher.Describe(profiles["Steam:730"]) == "prioridade alta · plano Alto desempenho");
        T.Assert(GameModeWatcher.Describe(profiles["Steam:730"], false) == "o jogo não deixou mudar a prioridade · plano Alto desempenho");
        T.Assert(GameModeWatcher.Describe(profiles["Steam:3"]) == "prioridade acima do normal");
        T.Assert(!GameModeWatcher.HasEffect(new GameProfile()) && GameModeWatcher.HasEffect(new GameProfile { Priority = "above" }));
    }
}
