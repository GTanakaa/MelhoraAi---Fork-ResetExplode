using Testes;

// Testes da lógica do app que rodam em qualquer PC: sem internet, sem administrador e sem ler o hardware.
// Rodar: dotnet run --project Testes   (o GitHub roda antes de publicar; se algum falhar, a versão não sai)
var tests = new (string Name, Action Run)[]
{
    ("Alertas", Alertas.Run),
    ("Inicializacao", Inicializacao.Run),
    ("Checkup", Checkup.Run),
    ("Limpeza", Limpeza.Run),
    ("Quedas", Quedas.Run),
    ("ModoJogo", ModoJogo.Run),
    ("Atualizacao", Atualizacao.Run),
    ("PingJogos", PingJogos.Run),
    ("Memoria", Memoria.Run),
    ("Relatorio", Relatorio.Run),
    ("PontoRestauracao", PontoRestauracao.Run),
    ("Temperaturas", Temperaturas.Run),
    ("AjusteGpu", AjusteGpu.Run),
    ("VersaoNova", VersaoNova.Run),
    ("SessaoJogo", SessaoJogo.Run),
    ("Seguranca", Seguranca.Run),
    ("IniciarComWindows", IniciarComWindows.Run),
};
int failed = 0;
foreach (var (name, run) in tests)
{
    try { run(); Console.WriteLine($"ok     {name}"); }
    catch (Exception ex) { failed++; Console.WriteLine($"FALHOU {name}: {ex.Message}\n{ex.StackTrace}"); }
}
Console.WriteLine(failed == 0 ? $"Todos os {tests.Length} grupos passaram." : $"{failed} grupo(s) falharam.");
return failed == 0 ? 0 : 1;

namespace Testes
{
    internal static class T
    {
        public static void Assert(bool ok, string? why = null) { if (!ok) throw new Exception("conferência falhou" + (why != null ? ": " + why : "")); }
        public static void Fail(string why) => throw new Exception(why);
    }
}
