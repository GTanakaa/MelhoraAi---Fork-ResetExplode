using System.Diagnostics;
using System.IO;
using System.Security;
using System.Text;

namespace ResetExplode;

/// <summary>
/// "Iniciar com o Windows" por uma tarefa agendada (o app pede administrador, e a chave Run do registro não abre programas elevados
/// sem perguntar). A tarefa abre o app escondido perto do relógio, 30 s depois do login, sem limite de tempo e também na bateria.
/// </summary>
public static class AutoStart
{
    private const string TaskName = "MelhoraAi";
    private static string TaskFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "Tasks", TaskName);

    public static bool IsEnabled() => File.Exists(TaskFile);

    /// <summary>A tarefa existe mas abre outro .exe (o app foi movido de pasta).</summary>
    public static bool PointsElsewhere(string exe)
    {
        try { return IsEnabled() && !File.ReadAllText(TaskFile).Contains(SecurityElement.Escape(exe), StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    public static string BuildXml(string exe, string user, string runLevel = "HighestAvailable") => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo><Description>Abre o Melhora Aí perto do relógio ao entrar no Windows.</Description></RegistrationInfo>
          <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{SecurityElement.Escape(user)}</UserId><Delay>PT30S</Delay></LogonTrigger></Triggers>
          <Principals><Principal id="Author"><UserId>{SecurityElement.Escape(user)}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>{runLevel}</RunLevel></Principal></Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
            <Priority>5</Priority>
          </Settings>
          <Actions Context="Author"><Exec><Command>{SecurityElement.Escape(exe)}</Command><Arguments>--tray</Arguments></Exec></Actions>
        </Task>
        """;

    /// <summary>Cria (ou recria) a tarefa. Devolve null se deu certo, ou a mensagem de erro.</summary>
    public static string? Enable(string exe, string user, string taskName = TaskName, string runLevel = "HighestAvailable")
    {
        string xml = Path.Combine(Path.GetTempPath(), $"melhoraai-task-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(xml, BuildXml(exe, user, runLevel), Encoding.Unicode);
            return SchTasks($"/Create /TN \"{taskName}\" /XML \"{xml}\" /F");
        }
        catch (Exception ex) { return ex.Message; }
        finally { try { File.Delete(xml); } catch { } }
    }

    public static string? Disable(string taskName = TaskName) => SchTasks($"/Delete /TN \"{taskName}\" /F");

    private static string? SchTasks(string args)
    {
        var psi = new ProcessStartInfo("schtasks.exe", args)
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi)!;
        string err = p.StandardError.ReadToEnd();
        p.StandardOutput.ReadToEnd();
        if (!p.WaitForExit(15000)) { try { p.Kill(); } catch { } return "o Agendador de Tarefas não respondeu"; }
        return p.ExitCode == 0 ? null : (err.Trim().Length > 0 ? err.Trim() : $"schtasks saiu com código {p.ExitCode}");
    }
}
