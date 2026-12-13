using System.Diagnostics;
using System.IO;
using ResetExplode;

namespace Testes;

internal static class Alertas
{
    public static void Run()
    {
        var r = new AlertRules();
        var t0 = new DateTime(2026, 12, 11, 20, 0, 0);
        // pico de uma leitura não avisa; duas seguidas avisam; depois só após 30 min
        T.Assert(r.Temp("gpu", "Placa de vídeo", 90, 87, t0, "x", "NavTune") == null);
        var a = r.Temp("gpu", "Placa de vídeo", 91.4f, 87, t0.AddSeconds(15), "x", "NavTune");
        T.Assert(a != null && a.Title == "Placa de vídeo a 91 °C" && a.Nav == "NavTune", a?.Title);
        T.Assert(r.Temp("gpu", "Placa de vídeo", 92, 87, t0.AddMinutes(5), "x", "NavTune") == null); // dentro dos 30 min
        T.Assert(r.Temp("gpu", "Placa de vídeo", 80, 87, t0.AddMinutes(6), "x", "NavTune") == null);  // esfriou: zera a sequência
        T.Assert(r.Temp("gpu", "Placa de vídeo", 90, 87, t0.AddMinutes(31), "x", "NavTune") == null); // 1ª leitura depois de esfriar
        T.Assert(r.Temp("gpu", "Placa de vídeo", 90, 87, t0.AddMinutes(32), "x", "NavTune") != null);
        T.Assert(r.Temp("cpu", "Processador", null, 95, t0, "x", "NavSensors") == null); // sem sensor
        // sensores são independentes
        T.Assert(r.Temp("cpu", "Processador", 96, 95, t0, "x", "NavSensors") == null && r.Temp("cpu", "Processador", 97, 95, t0.AddSeconds(15), "x", "NavSensors") != null);

        // quedas: só as depois da última verificação
        var ev = new List<CrashEvent> {
            new(t0.AddHours(-30), null, "Reinício brusco", "Sem tela azul."),
            new(t0.AddHours(-2), t0.AddHours(-3), "Energia cortada ou travamento", "Ficou 1h fora do ar."),
        };
        var c = AlertRules.Crashes(ev, t0.AddDays(-1));
        T.Assert(c != null && c.Title == "O PC desligou sem avisar: energia cortada ou travamento" && c.Nav == "NavCrash" && c.Text.Contains("Ficou 1h"), c?.Title);
        T.Assert(AlertRules.Crashes(ev, t0.AddDays(-2))!.Title == "O PC desligou sem avisar 2 vezes");
        T.Assert(AlertRules.Crashes(ev, t0) == null);

        T.Assert(AlertRules.Hardware(new HardwareErrors(0, 0, null, null)) == null);
        var hw = AlertRules.Hardware(new HardwareErrors(3, 1, null, null));
        T.Assert(hw!.Text.Contains("3 erro(s)") && hw.Text.Contains("1 reinício(s)"));

        // disco: avisa uma vez por estado; piorou → avisa de novo; desconhecido/bom não
        var alerted = new List<string>();
        var warn = new DiskHealthCard { Title = "SSD X", Serial = "S1", Verdict = DiskVerdict.Warning, Reasons = "Desgaste 92%" };
        T.Assert(AlertRules.Disks(new[] { warn, new DiskHealthCard { Title = "HD", Verdict = DiskVerdict.Unknown } }, alerted)!.Title == "Disco SSD X mostra sinais de desgaste");
        T.Assert(AlertRules.Disks(new[] { warn }, alerted) == null);
        var crit = new DiskHealthCard { Title = "SSD X", Serial = "S1", Verdict = DiskVerdict.Critical };
        var d = AlertRules.Disks(new[] { crit }, alerted);
        T.Assert(d!.Title.Contains("faça backup") && d.Nav == "NavDisks" && alerted.Count == 2);
    }
}
