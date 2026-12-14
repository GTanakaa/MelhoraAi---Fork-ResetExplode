using System.IO;

namespace ResetExplode;

/// <summary>Jogo vigiado pelo Modo jogo automático.</summary>
public sealed record GameModeTarget(string Game, string Exe, GameProfile Profile)
{
    public string ExeName => Path.GetFileNameWithoutExtension(Exe);
}

/// <summary>
/// Modo jogo automático: quando o .exe de um jogo com perfil aparece (aberto pela Steam, atalho ou pelo app), aplica a prioridade e o
/// plano de energia do perfil e desfaz quando ele fecha. Aqui só a parte pura (quem vigiar, quem está rodando); a execução fica na janela.
/// </summary>
public static class GameModeWatcher
{
    /// <summary>Só vale vigiar quem tem algo temporário a aplicar. GPU dedicada e tela cheia já ficam gravadas no .exe.</summary>
    public static bool HasEffect(GameProfile p) => p.Priority is "above" or "high" || p.HighPerfPlan;

    public static List<GameModeTarget> Targets(IEnumerable<LibGame> games, IReadOnlyDictionary<string, GameProfile> profiles, Func<LibGame, string?> guessExe)
    {
        var list = new List<GameModeTarget>();
        foreach (var g in games)
        {
            if (!profiles.TryGetValue(g.Key, out var p) || !HasEffect(p)) continue;
            string? exe = p.ExePath ?? g.ExePath ?? guessExe(g);
            if (!string.IsNullOrEmpty(exe)) list.Add(new GameModeTarget(g.Name, exe, p));
        }
        return list;
    }

    /// <summary>
    /// Primeiro jogo vigiado que está rodando. <paramref name="path"/> dá o caminho do .exe do processo, ou null quando o Windows não deixa
    /// ler (jogos com anticheat): aí basta o nome. Com o caminho legível, ele precisa ser o mesmo, para um "game.exe" qualquer não disparar.
    /// </summary>
    public static (GameModeTarget Target, int Pid)? Pick(IEnumerable<(int Pid, string Name)> running, IReadOnlyList<GameModeTarget> targets, Func<int, string?> path)
    {
        foreach (var (pid, name) in running)
            foreach (var t in targets)
            {
                if (!name.Equals(t.ExeName, StringComparison.OrdinalIgnoreCase)) continue;
                string? real = path(pid);
                if (real == null || real.Equals(t.Exe, StringComparison.OrdinalIgnoreCase)) return (t, pid);
            }
        return null;
    }

    public static string Describe(GameProfile p, bool priorityOk = true)
    {
        var parts = new List<string>();
        if (p.Priority is "above" or "high")
            parts.Add(priorityOk ? (p.Priority == "high" ? "prioridade alta" : "prioridade acima do normal") : "o jogo não deixou mudar a prioridade");
        if (p.HighPerfPlan && !X3dCheck.DualCcd) parts.Add("plano Alto desempenho");
        return string.Join(" · ", parts);
    }
}
