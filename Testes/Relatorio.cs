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
    }
}
