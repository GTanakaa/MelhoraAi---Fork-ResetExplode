using ResetExplode;

namespace Testes;

internal static class Manutencao
{
    public static void Run()
    {
        var start = new DateTime(2026, 12, 13, 8, 0, 0);
        T.Assert(!Maintenance.Due(null, start, start.AddMinutes(9)) && Maintenance.Due(null, start, start.AddMinutes(10)), "primeira vez: 10 min depois de abrir");
        T.Assert(!Maintenance.Due(start.AddDays(-29), start, start) && Maintenance.Due(start.AddDays(-30), start, start), "depois, a cada 30 dias");
        T.Assert(Maintenance.Due(start.AddDays(5), start, start), "data no futuro (relógio voltou): confere de novo");

        T.Assert(Maintenance.Build(500L << 20, null, null) == null, "pouco para limpar e drivers em dia: sem aviso");
        var clean = Maintenance.Build(4_500L << 20, null, null)!;
        T.Assert(clean.Nav == "NavOptimize" && clean.Text == "4,4 GB de arquivos temporários para limpar. Clique para limpar em MELHORA OTIMIZA.", clean.Text);
        var all = Maintenance.Build(2L << 30, "NVIDIA 591.44", "AMD 8.11.26.148")!;
        T.Assert(all.Nav == "NavDriver" && all.Title == "Manutenção do mês");
        T.Assert(all.Text == "2,0 GB de arquivos temporários para limpar; driver de vídeo NVIDIA 591.44 disponível; driver de chipset AMD 8.11.26.148 disponível. " +
                             "Clique para ver os drivers; a limpeza fica em MELHORA OTIMIZA.", all.Text);
        T.Assert(Maintenance.Build(0, null, "AMD 8.11")!.Text == "Driver de chipset AMD 8.11 disponível. Clique para ver em MELHORA DRIVER.");
        T.Assert(all.Text.Length <= 255, "cabe na notificação do Windows");
    }
}
