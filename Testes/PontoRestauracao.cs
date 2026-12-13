using System.Diagnostics;
using System.IO;
using ResetExplode;

namespace Testes;

internal static class PontoRestauracao
{
    public static void Run()
    {
        var now = new DateTime(2026, 12, 11, 20, 0, 0);
        T.Assert(!RestorePoint.IsRecent(null, now));
        T.Assert(RestorePoint.IsRecent(now.AddHours(-23), now));
        T.Assert(!RestorePoint.IsRecent(now.AddHours(-25), now));
        T.Assert(!RestorePoint.IsRecent(now.AddDays(3), now), "data no futuro (relógio errado) não conta");
        T.Assert(RestorePoint.Ago(now.AddMinutes(-30), now) == "há 30 min" && RestorePoint.Ago(now.AddHours(-5), now) == "há 5 h" && RestorePoint.Ago(now.AddDays(-3), now) == "há 3 dia(s)");
    }
}
