using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ResetExplode;

/// <summary>
/// Ryzen X3D com dois CCDs (7900X3D, 7950X3D, 9900X3D, 9950X3D): só um CCD tem o 3D V-Cache. O driver de chipset da AMD
/// ("AMD 3D V-Cache Performance Optimizer") usa a Xbox Game Bar para saber que um jogo abriu e estaciona o outro CCD, o que
/// só funciona no plano Equilibrado. No Alto desempenho o jogo pode rodar nos núcleos sem o cache.
/// </summary>
public static class X3dCheck
{
    internal const string Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";

    private static readonly Lazy<string> Cpu = new(() =>
    {
        try { return (Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "") as string ?? "").Trim(); }
        catch { return ""; }
    });

    public static string CpuName => Cpu.Value;

    internal static bool IsDualCcd(string cpu) => Regex.IsMatch(cpu, @"\b(7900|7950|9900|9950)X3D", RegexOptions.IgnoreCase);

    /// <summary>Este PC tem um X3D de dois CCDs: o app nunca ativa o Alto desempenho nele.</summary>
    public static bool DualCcd => IsDualCcd(CpuName);

    public static IEnumerable<CheckFinding> Run() =>
        DualCcd ? Findings(CpuName, GameLauncher.ActiveScheme(), HasOptimizer(), HasGameBar()) : [];

    internal static IEnumerable<CheckFinding> Findings(string cpu, string? scheme, bool optimizer, bool gameBar)
    {
        string why = $"O {cpu} tem dois grupos de núcleos e só um tem o cache extra (3D V-Cache), que é o que dá FPS nos jogos. " +
                     "No plano Equilibrado, o driver da AMD manda o jogo para esses núcleos; no Alto desempenho isso não acontece e o jogo pode rodar nos núcleos sem o cache.";
        yield return string.Equals(scheme, Balanced, StringComparison.OrdinalIgnoreCase)
            ? new(true, "Ryzen X3D: plano Equilibrado", why)
            : new(false, "Ryzen X3D: use o plano Equilibrado",
                  why + " Neste processador o app não ativa o Alto desempenho, nem no perfil dos jogos. Se algum programa trocar o plano (o SteamVR, por exemplo), volte aqui.")
              { FixLabel = "USAR EQUILIBRADO", Fix = "x3dplan:" };

        yield return optimizer
            ? new(true, "Ryzen X3D: driver do 3D V-Cache instalado", "O \"AMD 3D V-Cache Performance Optimizer\", do driver de chipset da AMD, está instalado.")
            : new(false, "Ryzen X3D: falta o driver do 3D V-Cache",
                  "Instale o driver de chipset da AMD mais recente: ele traz o \"AMD 3D V-Cache Performance Optimizer\", que manda o jogo para os núcleos com o cache.")
              { FixLabel = "ABRIR DRIVERS", Fix = "nav:NavDriver" };

        yield return gameBar
            ? new(true, "Ryzen X3D: Xbox Game Bar instalado",
                  "O driver da AMD usa a Game Bar para saber que um jogo abriu. Se um jogo não for reconhecido, abra a Game Bar (Win+G) dentro dele e marque \"Lembrar que isto é um jogo\".")
            : new(false, "Ryzen X3D: falta o Xbox Game Bar",
                  "O driver da AMD usa a Game Bar para saber que um jogo abriu. Sem ela, o jogo não vai para os núcleos com o cache. Instale pela Microsoft Store e deixe o Modo de Jogo ligado.")
              { FixLabel = "ABRIR NA STORE", Fix = "uri:ms-windows-store://pdp/?productid=9NZKPSTSNW4P" };
    }

    private static bool HasOptimizer()
    {
        try
        {
            using var s = new ManagementObjectSearcher("SELECT Name FROM Win32_PnPEntity WHERE Name LIKE '%3D V-Cache%'");
            return s.Get().Count > 0;
        }
        catch { return false; }
    }

    private static bool HasGameBar()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages");
            return k?.GetSubKeyNames().Any(n => n.StartsWith("Microsoft.XboxGamingOverlay_", StringComparison.OrdinalIgnoreCase)) == true;
        }
        catch { return false; }
    }
}
