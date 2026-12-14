using ResetExplode;

namespace Testes;

internal static class X3d
{
    public static void Run()
    {
        foreach (var c in new[] { "AMD Ryzen 9 7950X3D 16-Core Processor", "AMD Ryzen 9 7900X3D 12-Core Processor", "AMD Ryzen 9 9950X3D 16-Core Processor", "AMD Ryzen 9 9900X3D 12-Core Processor" })
            T.Assert(X3dCheck.IsDualCcd(c), c);
        // Um CCD só (todo o cache vale para todos os núcleos) e não-X3D: o Alto desempenho continua liberado.
        foreach (var c in new[] { "AMD Ryzen 7 7800X3D 8-Core Processor", "AMD Ryzen 7 9800X3D 8-Core Processor", "AMD Ryzen 7 5800X3D 8-Core Processor",
                                  "AMD Ryzen 5 7600X3D 6-Core Processor", "AMD Ryzen 9 7950X 16-Core Processor", "AMD Ryzen 9 9950X 16-Core Processor",
                                  "13th Gen Intel(R) Core(TM) i9-13900K", "AMD Ryzen 5 5600X3D 6-Core Processor", "" })
            T.Assert(!X3dCheck.IsDualCcd(c), c);

        const string hp = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
        var bad = X3dCheck.Findings("AMD Ryzen 9 7950X3D", hp, false, false).ToList();
        T.Assert(bad.Count == 3 && bad.All(f => f.Ok == false), "três avisos");
        T.Assert(bad[0].Fix == "x3dplan:" && bad[1].Fix == "nav:NavDriver" && bad[2].Fix!.StartsWith("uri:ms-windows-store://"), "botões");
        var good = X3dCheck.Findings("AMD Ryzen 9 7950X3D", X3dCheck.Balanced.ToUpperInvariant(), true, true).ToList();
        T.Assert(good.Count == 3 && good.All(f => f.Ok == true && f.Fix == null), "tudo certo");
        T.Assert(X3dCheck.Findings("x", null, true, true).First().Ok == false, "plano desconhecido não passa como certo");
        T.Assert(X3dCheck.Balanced == "381b4222-f694-41f0-9685-ff5bb260df2e", "GUID do Equilibrado");
    }
}
