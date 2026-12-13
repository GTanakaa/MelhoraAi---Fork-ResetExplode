using System.Diagnostics;
using System.IO;
using ResetExplode;

namespace Testes;

internal static class Quedas
{
    public static void Run()
    {
        // SYSTEMTIME do evento 6008 real deste PC (04/12 11:28:18 local = 14:28:18 UTC)
        var raw = new byte[64];
        void Put(int off, params ushort[] w) { for (int i = 0; i < w.Length; i++) BitConverter.GetBytes(w[i]).CopyTo(raw, off + 2 * i); }
        Put(0, 2026, 12, 5, 4, 11, 28, 18, 0); Put(16, 2026, 12, 5, 4, 14, 28, 18, 0);
        T.Assert(CrashDiagnostics.FromSystemTime(raw, 16) == new DateTime(2026, 12, 4, 14, 28, 18, DateTimeKind.Utc));
        T.Assert(CrashDiagnostics.FromSystemTime(new byte[64], 16) == null);   // zerado = inválido, não estoura
        T.Assert(CrashDiagnostics.Duration(TimeSpan.FromMinutes(199)) == "3h19");
        T.Assert(CrashDiagnostics.Duration(TimeSpan.FromHours(25.5)) == "1d 1h");
        var b = DateTime.Now;
        T.Assert(CrashDiagnostics.Classify(b, null, new Dictionary<string,string>{{"BugcheckCode","209"}}).Title == "Tela azul (código 0xD1)");
        T.Assert(CrashDiagnostics.Classify(b, b.AddHours(-3), new Dictionary<string,string>()).Title.StartsWith("Energia"));
        T.Assert(CrashDiagnostics.Classify(b, b.AddMinutes(-1), new Dictionary<string,string>()).Title == "Reinício brusco");
        T.Assert(CrashDiagnostics.Classify(b, null, new Dictionary<string,string>{{"LongPowerButtonPressDetected","true"}}).Title.StartsWith("Desligado"));
    }
}
