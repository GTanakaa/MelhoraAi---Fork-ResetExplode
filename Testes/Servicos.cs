using ResetExplode;

namespace Testes;

internal static class Servicos
{
    public static void Run()
    {
        // Nunca oferecidos: o que encontrei iniciando sozinho de verdade (VPN, antivírus, backup, acesso remoto, drivers, periféricos)
        // e os parecidos que não são só atualizadores.
        foreach (var s in new[] { "AnyDesk", "AVP21.27", "MacriumService", "OpenVPNService", "Tailscale", "Parsec", "NVDisplay.ContainerLocalSystem",
                                  "LGHUBUpdaterService", "logi_lamparray_service", "XboxService", "GameInputRedistService", "edgeupdate", "wuauserv",
                                  "gupdatem", "bravem", "dbupdatem", "DbxSvc", "AGSService", "AGMService", "TeamViewer", "GoogleChromeElevationService",
                                  "BraveElevationService", "gupdate2", "xgupdate", "GoogleUpdaterServiceX", "WinDefend", "Steam Client Service" })
            T.Assert(BackgroundServices.Match(s) == null, s);
        foreach (var s in new[] { "gupdate", "GoogleUpdaterService159.0.8140.0", "GoogleUpdaterInternalService159.0.8140.0", "brave", "dbupdate", "AdobeARMservice" })
            T.Assert(BackgroundServices.Match(s) != null, s);

        var backup = new Dictionary<string, string> { ["dbupdate"] = "delayed-auto" };
        var rows = BackgroundServices.Build(new[]
        {
            ("GoogleUpdaterService159.0.8140.0", "Auto"),
            ("gupdate", "Manual"),        // já estava em Manual: nada a fazer, não aparece
            ("dbupdate", "Manual"),       // passado por aqui: aparece com DESFAZER
            ("AdobeARMservice", "Disabled"),
            ("Tailscale", "Auto"),
        }, backup);
        T.Assert(rows.Count == 2, string.Join(", ", rows.Select(r => r.Service)));
        T.Assert(rows.Any(r => r.Service.StartsWith("GoogleUpdaterService") && r.IsAuto && r.Action == "PASSAR PARA MANUAL"), "Google");
        T.Assert(rows.Any(r => r.Service == "dbupdate" && !r.IsAuto && r.Action == "DESFAZER"), "desfazer");

        T.Assert(BackgroundServices.Message(0) == null && BackgroundServices.Message(1060)!.Contains("não existe") && BackgroundServices.Message(5)!.Contains("administrador"), "mensagens");
        T.Assert(BackgroundServices.SetManualAsync("Tailscale").Result == "serviço fora da lista", "sc.exe só para a lista");
        T.Assert(BackgroundServices.RestoreAsync("gupdate", "disabled").Result != null, "só volta para automático");
        T.Assert(BackgroundServices.SetManualAsync("gupdate\" start= disabled & x").Result == "serviço fora da lista", "injeção");
    }
}
