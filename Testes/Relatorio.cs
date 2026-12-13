using System.Diagnostics;
using System.IO;
using ResetExplode;

namespace Testes;

internal static class Relatorio
{
    public static void Run()
    {
        foreach (var k in new[] { "Nº de série", "Serial", "Nome do computador", "IP / Gateway / DNS", "Endereço MAC", "DNS" })
            T.Assert(ReportBuilder.IsPrivate(k), k);
        foreach (var k in new[] { "Download", "Upload", "Adaptador", "Desgaste", "Resolução de DNS em ms".Replace("DNS", "nomes"), "Tipo", "Capacidade", "Firmware", "Ripple" })
            T.Assert(!ReportBuilder.IsPrivate(k), k);
        var net = new DiskHealthCard { Title = "Conexão", Meta = "Wi-Fi", Label = "ESTÁVEL", Reasons = "ok", Metrics = new() {
            new("Roteador (192.168.0.1)", "2 ms"), new("Internet · Cloudflare (1.1.1.1)", "12 ms"), new("Roteador v6 (fe80::1)", "2 ms"),
            new("Download", "300 Mbps"), new("IP / Gateway / DNS", "192.168.0.10 / 192.168.0.1 / 192.168.0.1") } };
        var d = ReportBuilder.ToDisk(net);
        T.Assert(d.Metrics.Count == 4 && d.Metrics[0].Key == "Roteador" && d.Metrics[1].Key == "Internet · Cloudflare" && d.Metrics[2].Key == "Roteador v6", string.Join(" | ", d.Metrics));
        var data = new ReportData { AppVersion = "0.18.0", Network = { d },
            System = new[] { new InfoNode { Header = "Sistema operacional" } }.Select(n => { n.Add("Nome do computador", Environment.MachineName); n.Add("Build", "26300"); return n; }).Select(ReportBuilder.ToNode).Where(n => n != null).Cast<ReportNode>().ToList() };
        foreach (var text in new[] { ReportBuilder.Html(data), ReportBuilder.Json(data) })
        {
            T.Assert(!text.Contains(Environment.MachineName, StringComparison.OrdinalIgnoreCase), "nome do PC no relatório");
            T.Assert(!text.Contains("192.168.") && !text.Contains("fe80"), "IP no relatório");
            T.Assert(text.Contains("26300") && text.Contains("300 Mbps"));
        }

        // Limpeza final do texto: pega o dado venha de onde vier, sem estragar números de versão.
        T.Assert(ReportBuilder.Scrub(@"C:\Users\João\Jogos", ["João"]) == @"C:\Users\[removido]\Jogos", "usuário no caminho");
        T.Assert(!ReportBuilder.Scrub(System.Net.WebUtility.HtmlEncode("pasta de João"), ["João"]).Contains("Jo"), "usuário com acento no HTML");
        T.Assert(ReportBuilder.Scrub("Joãozinho", ["João"]) == "Joãozinho", "palavra maior fica");
        T.Assert(ReportBuilder.Scrub("ip 192.168.0.10 e 192.168.0.100", ["192.168.0.10"]) == "ip [removido] e 192.168.0.100", "IP exato");
        T.Assert(ReportBuilder.Scrub("driver 1.192.168.0.10", ["192.168.0.10"]) == "driver 1.192.168.0.10", "versão intacta");
        T.Assert(ReportBuilder.Scrub("PC gamer", ["PC"]) == "PC gamer", "segredo curto demais é ignorado");

        // Relatório real com o Checkup: nada deste PC sobra, mesmo escondido num campo de nome inocente.
        var secrets = ReportBuilder.Secrets();
        T.Assert(secrets.Contains(Environment.MachineName) && secrets.Contains(Environment.UserName), "segredos do PC");
        var full = new ReportData
        {
            System = [new ReportNode("Pasta", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + " em " + Environment.MachineName, null)],
            Checkup = { new CheckFinding(false, "Plano de energia", "Equilibrado") },
        };
        foreach (var text in new[] { ReportBuilder.Html(full), ReportBuilder.Json(full) }.Select(x => ReportBuilder.Scrub(x, secrets)))
        {
            foreach (var s in secrets.Where(s => s.Length >= 3))
                T.Assert(!System.Text.RegularExpressions.Regex.IsMatch(text, $@"(?<![\w.]){System.Text.RegularExpressions.Regex.Escape(s)}(?![\w]|\.\d)", System.Text.RegularExpressions.RegexOptions.IgnoreCase), "sobrou no relatório: um dado deste PC");
            T.Assert(text.Contains("Plano de energia") && text.Contains("ATENÇÃO"), "Checkup no relatório");
        }
    }
}
