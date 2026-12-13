using System.Diagnostics;
using System.IO;
using ResetExplode;

namespace Testes;

internal static class PingJogos
{
    public static void Run()
    {
        var v = GamePing.ParseValve("""{"pops":{"gru":{"desc":"Sao Paulo","relays":[{"ipv4":"x"},{"ipv4":"1.2.3.4"}]},"mia":{"desc":"sem relays"},"v6":{"relays":[{"ipv4":"::1"}]},"bad":5,"x":{"relays":[7,{"ipv4":"5.6.7.8"}]}}}""");
        T.Assert(v.Count == 2 && v[1].Ip.ToString() == "5.6.7.8" && v[0].Name == "Sao Paulo" && v[0].Ip.ToString() == "1.2.3.4");
        T.Assert(GamePing.ParseValve("{}").Count == 0);
        var r = GamePing.Row("A", "", new() { 10, 20, 10 }, 4);
        T.Assert(Math.Abs(r.Avg - 40.0/3) < 0.01 && r.Jitter == 10 && r.LossPct == 25 && r.Quality == "INSTÁVEL");
        var dead = GamePing.Row("D", "", new(), 15);
        T.Assert(!dead.Answered && dead.LossPct == 100 && dead.PingText == "sem resposta");
        var s = GamePing.Sort(new[] { dead, r, GamePing.Row("B", "", new() { 50, 50 }, 2), GamePing.Row("C", "", new() { 30 }, 1) });
        T.Assert(string.Concat(s.Select(x => x.Region)) == "CBAD", string.Concat(s.Select(x => x.Region)));
        T.Assert(GamePing.Summarize(new() { dead }).StartsWith("Nenhum"));
    }
}
