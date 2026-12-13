using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

// O app roda como administrador: DLLs do Windows e da NVIDIA (nvml.dll) só da System32, nunca da pasta do .exe
// (na pasta Downloads, um arquivo com o mesmo nome baixado por engano seria carregado como administrador).
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace ResetExplode;

public partial class App : Application
{
    // Uma única instância: abrir o MELHORA AÍ de novo só traz a janela que já está aberta para a frente.
    private static Mutex? _single;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string? cls, string title);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int pid);

    protected override void OnStartup(StartupEventArgs e)
    {
        // Aberto pela atualização: espera a versão antiga fechar (até 20 s), senão a trava abaixo faria esta desistir
        int i = Array.IndexOf(e.Args, "--after-update");
        if (i >= 0 && i + 1 < e.Args.Length && int.TryParse(e.Args[i + 1], out int oldPid))
        {
            try { using var old = System.Diagnostics.Process.GetProcessById(oldPid); old.WaitForExit(20000); }
            catch (ArgumentException) { } // já fechou
        }

        bool first;
        try { _single = new Mutex(true, @"Local\ResetExplode.SingleInstance", out first); }
        catch (UnauthorizedAccessException) { first = false; } // criado por outra instância com outro nível de permissão

        if (!first)
        {
            IntPtr h = FindWindow(null, "MELHORA AÍ");
            if (h != IntPtr.Zero)
            {
                // a janela pode estar escondida perto do relógio: ela mesma se mostra ao receber o aviso
                AllowSetForegroundWindow(-1);
                PostMessage(h, ResetExplode.MainWindow.ShowMeMessage, IntPtr.Zero, IntPtr.Zero);
            }
            Shutdown();
            return;
        }
        base.OnStartup(e);
        // depois que a parte gráfica carregou: apaga extrações de versões antigas
        _ = Task.Run(async () => { await Task.Delay(TimeSpan.FromSeconds(30)); Program.CleanOldExtractions(); });
        var w = new MainWindow();
        if (e.Args.Contains("--tray")) w.StartInTray(); // aberto pelo Windows: só o ícone perto do relógio
        else w.Show();
    }
}
