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
    ("Pesando", Pesando.Run),
    ("Reparo", Reparo.Run),
    ("Chipset", Chipset.Run),
    ("Manutencao", Manutencao.Run),
    ("Dns", Testes.Dns.Run),
    ("Bios", Bios.Run),
    ("Trim", Trim.Run),
    ("Preinstalados", Preinstalados.Run),
    ("Servicos", Servicos.Run),
    ("JogoHd", JogoHd.Run),
    ("X3d", X3d.Run),
    ("Entrega", Entrega.Run),
};
// O app usa o formato do Windows (vírgula decimal, datas dd/MM) e os textos esperados aqui são do Windows em português;
// a máquina do GitHub é em inglês
System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.CurrentCulture = new("pt-BR");
int failed = 0;
foreach (var (name, run) in tests)
{
    try { run(); Console.WriteLine($"ok     {name}"); }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine($"FALHOU {name}: {ex.Message}\n{ex.StackTrace}");
        // no GitHub vira um aviso visível na página da execução, sem precisar abrir o log
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true") Console.WriteLine($"::error::{name}: {ex.Message.ReplaceLineEndings(" ")}");
    }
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
