namespace ResetExplode;

// Manutenção mensal (roda no timer dos alertas, com a janela aberta ou escondida)
public partial class MainWindow
{
    private readonly DateTime _appStart = DateTime.Now;
    private bool _maintBusy;

    /// <summary>Confere se chegou a hora e, longe de jogos e de uso pesado, faz a verificação. Devolve o aviso (ou null).</summary>
    private async Task<AlertMsg?> MaintenanceTickAsync(bool heavy)
    {
        if (!_settings.MaintenanceEnabled || _maintBusy || heavy || !Maintenance.Due(_settings.MaintenanceCheckedAt, _appStart, DateTime.Now)) return null;
        _maintBusy = true;
        try
        {
            var (clean, gpu, chip) = await Task.Run(async () =>
            {
                long bytes = 0;
                try { bytes = DiskCleaner.Categories().Where(c => c.Selected).Sum(c => DiskCleaner.Measure(c, DateTime.UtcNow)); } catch { }
                string? gpuNew = null, chipNew = null;
                try
                {
                    foreach (var g in DriverManager.ReadGpus().Where(g => g.Vendor == "NVIDIA"))
                    {
                        await DriverManager.CheckNvidiaAsync(g, false, CancellationToken.None);
                        if (g.UpdateAvailable) { gpuNew = "NVIDIA " + g.Latest; break; }
                    }
                }
                catch { }
                try
                {
                    var c = DriverManager.ReadChipset();
                    await DriverManager.CheckChipsetAsync(c, CancellationToken.None);
                    if (c.Vendor == "AMD" && c.Latest.Length > 0 && (c.Installed.Length == 0 || DriverManager.IsNewer(c.Latest, c.Installed))) chipNew = "AMD " + c.Latest;
                }
                catch { }
                return (bytes, gpuNew, chipNew);
            });
            _settings.MaintenanceCheckedAt = DateTime.Now;
            try { _settings.Save(); } catch { }
            return Maintenance.Build(clean, gpu, chip);
        }
        finally { _maintBusy = false; }
    }
}
