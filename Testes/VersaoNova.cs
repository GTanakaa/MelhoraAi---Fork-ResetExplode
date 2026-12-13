using System.Diagnostics;
using System.IO;
using ResetExplode;

namespace Testes;

internal static class VersaoNova
{
    public static void Run()
    {
        T.Assert(UpdateChecker.ShaOf("0.18.0+E7A17EEeed5e25c0b1aa404a55e453b892037131") == "e7a17eeeed5e25c0b1aa404a55e453b892037131");
        T.Assert(UpdateChecker.ShaOf("0.18.0") == null && UpdateChecker.ShaOf("0.18.0+abc") == null && UpdateChecker.ShaOf("1+zzzzzzzz") == null && UpdateChecker.ShaOf(null) == null);
        var rel = UpdateChecker.ParseRelease("""{"tag_name":"latest","draft":false,"target_commitish":"e7a17eeeed5e25c0b1aa404a55e453b892037131","html_url":"https://github.com/x/y/releases/tag/latest","published_at":"2026-12-11T20:00:00Z"}""");
        T.Assert(rel!.Sha.StartsWith("e7a17ee") && rel.Url.EndsWith("/tag/latest") && rel.Published.Year == 2026);
        T.Assert(UpdateChecker.ParseRelease("""{"draft":true,"target_commitish":"e7a17eeeed5e25c0b1aa404a55e453b892037131"}""") == null);
        T.Assert(UpdateChecker.ParseRelease("""{"target_commitish":"main"}""") == null); // release sem commit fixo: não compara
        T.Assert(UpdateChecker.ReleaseIsNewer("""{"status":"ahead"}""") && !UpdateChecker.ReleaseIsNewer("""{"status":"behind"}""") && !UpdateChecker.ReleaseIsNewer("""{"status":"identical"}"""));
    }
}
