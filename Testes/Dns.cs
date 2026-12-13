using ResetExplode;

namespace Testes;

internal static class Dns
{
    public static void Run()
    {
        var q = DnsSpeed.BuildQuery(0x1234, "google.com");
        T.Assert(q.SequenceEqual(new byte[] { 0x12, 0x34, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 6, (byte)'g', (byte)'o', (byte)'o', (byte)'g', (byte)'l', (byte)'e',
                                              3, (byte)'c', (byte)'o', (byte)'m', 0, 0, 1, 0, 1 }), "pacote de consulta");
        T.Assert(DnsSpeed.Median(new() { 9, 1, 5 }) == 5 && DnsSpeed.Median(new() { 1, 2, 3, 10 }) == 2.5 && DnsSpeed.Median(new()) == null);

        DnsResult R(string n, double? ms, bool cur = false, int failed = 0, bool provider = true) =>
            new() { Name = n, MedianMs = ms, Current = cur, Failed = failed, Total = 24, Provider = provider ? DnsSpeed.Providers.First(p => p.Name == (n == "Atual" ? "Google" : n)) : null };
        var cf = R("Cloudflare", 8);
        // atual lento: troca pelo mais rápido
        T.Assert(DnsSpeed.Recommend(new() { cf, R("Google", 12), R("Atual", 45, cur: true, provider: false) }) == cf);
        // diferença pequena (menos de 10 ms ou de 20%): não vale trocar
        T.Assert(DnsSpeed.Recommend(new() { cf, R("Atual", 15, cur: true, provider: false) }) == null);
        T.Assert(DnsSpeed.Recommend(new() { R("Cloudflare", 50), R("Atual", 61, cur: true, provider: false) }) == null, "11 ms mas só 18% mais rápido");
        // atual perdendo consultas ou sem resposta: troca
        T.Assert(DnsSpeed.Recommend(new() { cf, R("Atual", 9, cur: true, failed: 6, provider: false) }) == cf);
        T.Assert(DnsSpeed.Recommend(new() { cf, R("Atual", null, cur: true, failed: 24, provider: false) }) == cf);
        // o mais rápido já é o atual; público que perde consultas não é indicado
        T.Assert(DnsSpeed.Recommend(new() { R("Cloudflare", 8, cur: true), R("Google", 20) }) == null);
        T.Assert(DnsSpeed.Recommend(new() { R("Quad9", 3, failed: 5), R("Atual", 40, cur: true, provider: false) })?.Name == null, "Quad9 perdeu 5 de 24");

        T.Assert(DnsSpeed.Summary(new() { cf, R("Atual", 45, cur: true, provider: false) }, cf).StartsWith("Cloudflare responde em 8 ms, contra 45 ms do DNS que você usa hoje."));
        T.Assert(DnsSpeed.Summary(new() { R("Atual", 5, cur: true, provider: false) }, null).Contains("do roteador ou do provedor, 5 ms"));
        T.Assert(!R("Cloudflare", 8, cur: true).CanUse && cf.CanUse && !R("Atual", 5, cur: true, provider: false).CanUse);
    }
}
