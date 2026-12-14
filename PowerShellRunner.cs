using System.Diagnostics;
using System.IO;
using System.Text;

namespace ResetExplode;

/// <summary>Roda um comando no Windows PowerShell 5.1 do sistema, sem janela, e devolve código e saída (UTF-8).</summary>
public static class PowerShellRunner
{
    public static async Task<(int Code, string Output)> RunAsync(string command)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"[Console]::OutputEncoding=[Text.Encoding]::UTF8; $ErrorActionPreference='Stop'; {command}\"")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        using var p = Process.Start(psi)!;
        var outTask = p.StandardOutput.ReadToEndAsync();
        var errTask = p.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException) { try { p.Kill(true); } catch { } return (-1, "demorou demais"); }
        return (p.ExitCode, (await outTask) + "\n" + (await errTask));
    }
}
