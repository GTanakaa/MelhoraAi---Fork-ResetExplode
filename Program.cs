using System.Diagnostics;
using System.IO;

namespace ResetExplode;

/// <summary>Entrada do app: antes de qualquer janela, garante que os componentes extraídos venham da pasta protegida.</summary>
public static class Program
{
    private const string ExtractVar = "DOTNET_BUNDLE_EXTRACT_BASE_DIR";

    [STAThread]
    public static void Main()
    {
        if (RelaunchFromSecureDir()) return;
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    /// <summary>
    /// O .exe é um arquivo único: ao abrir, o .NET extrai as DLLs da parte gráfica para %TEMP%\.net, pasta que qualquer
    /// programa comum altera. A cópia em Arquivos de Programas abre como administrador sem perguntar (Iniciar com o Windows,
    /// atualização), então ela se reabre extraindo em Arquivos de Programas\MelhoraAi\cache. Até aqui nenhuma DLL extraída
    /// foi carregada: só código do próprio .exe rodou.
    /// </summary>
    private static bool RelaunchFromSecureDir()
    {
        string? exe = Environment.ProcessPath;
        if (exe == null || !AutoStart.IsSecureCopy(exe)) return false;
        string dir = AutoStart.ExtractDir;
        if (string.Equals(Environment.GetEnvironmentVariable(ExtractVar), dir, StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            Directory.CreateDirectory(dir);
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
            foreach (var a in Environment.GetCommandLineArgs().Skip(1)) psi.ArgumentList.Add(a);
            psi.Environment[ExtractVar] = dir;
            using var p = Process.Start(psi);
            return p != null;
        }
        catch { return false; } // não conseguiu: abre assim mesmo, como antes
    }

    /// <summary>
    /// Cada versão extrai numa pasta nova e o .NET nunca apaga as antigas (~30 MB cada). Apaga as de versões anteriores,
    /// só dentro de %TEMP%\.net\MelhoraAi ou da pasta protegida, e só se achar a pasta em uso por esta versão.
    /// </summary>
    public static void CleanOldExtractions()
    {
        try
        {
            string? current = Process.GetCurrentProcess().Modules.Cast<ProcessModule>()
                .Select(m => m.FileName)
                .FirstOrDefault(f => Path.GetFileName(f).Equals("PresentationNative_cor3.dll", StringComparison.OrdinalIgnoreCase)) is string f
                ? Path.GetDirectoryName(f) : null;
            string? parent = current == null ? null : Path.GetDirectoryName(current);
            string? root = parent == null ? null : Path.GetDirectoryName(parent);
            if (root == null || !IsExtractionRoot(root)) return;
            foreach (var d in Directory.GetDirectories(parent!))
                if (!d.Equals(current, StringComparison.OrdinalIgnoreCase))
                    try { Directory.Delete(d, true); } catch { } // versão antiga ainda aberta: fica para a próxima
        }
        catch { }
    }

    internal static bool IsExtractionRoot(string root)
    {
        static string N(string p) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
        return N(root).Equals(N(Path.Combine(Path.GetTempPath(), ".net")), StringComparison.OrdinalIgnoreCase)
            || N(root).Equals(N(AutoStart.ExtractDir), StringComparison.OrdinalIgnoreCase);
    }
}
