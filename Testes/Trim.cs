using ResetExplode;

namespace Testes;

internal static class Trim
{
    public static void Run()
    {
        var now = new DateTime(2026, 12, 13, 12, 0, 0);
        T.Assert(DiskOptimize.VolumeLetter("KINGSTON-F (D:)") == "D" && DiskOptimize.VolumeLetter("(c:)") == "C" && DiskOptimize.VolumeLetter("Backup (antigo) (E:)") == "E");
        T.Assert(DiskOptimize.VolumeLetter("sem letra") == null && DiskOptimize.VolumeLetter(null) == null);

        OptVolume V(string media, string bus, int? daysAgo, int? failDaysAgo = null) =>
            new("C", media, bus, "Disco", daysAgo is int d ? now.AddDays(-d) : null, failDaysAgo is int f ? now.AddDays(-f) : null, "O volume não aceita a operação. ");

        var ok = DiskOptimize.Assess(V("SSD", "NVMe", 7), true, now);
        T.Assert(ok.Ok == true && ok.Title == "C: · Disco: otimizado há 7 dias" && ok.Fix == "opt:C", ok.Title);
        var late = DiskOptimize.Assess(V("SSD", "SATA", 45), true, now);
        T.Assert(late.Ok == false && late.FixLabel == "OTIMIZAR" && late.Detail.Contains("só o TRIM") && late.Detail.Contains("Não desfragmenta"), late.Detail);
        T.Assert(DiskOptimize.Assess(V("SSD", "SATA", 30), true, now).Ok == true, "30 dias ainda está em dia");
        T.Assert(DiskOptimize.Assess(V("SSD", "SATA", null), true, now).Title.EndsWith("sem registro de otimização no histórico do Windows"));
        // falha depois do último sucesso aparece; falha antiga não
        var failed = DiskOptimize.Assess(V("SSD", "SATA", 10, 2), true, now);
        T.Assert(failed.Ok == false && failed.Detail.Contains("A última tentativa falhou (11/12): O volume não aceita a operação."), failed.Detail);
        T.Assert(DiskOptimize.Assess(V("SSD", "SATA", 2, 10), true, now).Ok == true);
        // HD desfragmenta (com aviso de demora); USB, RAID e desconhecido sem botão
        T.Assert(DiskOptimize.Assess(V("HDD", "SATA", 60), true, now).Detail.Contains("desfragmenta"));
        foreach (var (m, b) in new[] { ("SSD", "USB"), ("SSD", "RAID"), ("", "SATA"), ("SSD", "Virtual") })
        {
            var x = DiskOptimize.Assess(V(m, b, 90), true, now);
            T.Assert(x.Ok == null && x.Fix == null, $"{m}/{b} não oferece otimizar");
        }
        // TRIM desligado
        var off = DiskOptimize.Findings([V("SSD", "SATA", 3)], false, true, now);
        T.Assert(off[0].Title.EndsWith("TRIM desligado") && off.Any(f => f.Fix == "trim"));
        T.Assert(!DiskOptimize.Findings([V("HDD", "SATA", 3)], false, true, now).Any(f => f.Fix == "trim"), "só HD: não oferece TRIM");
        // tarefa semanal desligada
        T.Assert(DiskOptimize.Findings([V("SSD", "SATA", 3)], true, false, now).Any(f => f.Fix == "task"));
        T.Assert(!DiskOptimize.Findings([V("SSD", "SATA", 3)], true, null, now).Any(f => f.Fix == "task"), "não leu a tarefa: não acusa");
    }
}
