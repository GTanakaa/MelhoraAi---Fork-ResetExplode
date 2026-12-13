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

    /// <summary>
    /// Pasta que só administrador altera. A tarefa abre o app como administrador sem perguntar: se abrisse o .exe na pasta
    /// Downloads, qualquer programa comum poderia trocá-lo e ganhar acesso de administrador em todo login.
    /// </summary>
    public static string SecureDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MelhoraAi");
    public static string SecureExe => Path.Combine(SecureDir, "MelhoraAi.exe");
    /// <summary>Onde a cópia protegida extrai as DLLs da parte gráfica (veja Program).</summary>
    public static string ExtractDir => Path.Combine(SecureDir, "cache");

    public static bool IsEnabled() => File.Exists(TaskFile);

    /// <summary>A tarefa existe mas abre outro .exe (versões antigas apontavam para onde o app estivesse).</summary>
    public static bool PointsElsewhere(string exe)
    {
        try { return IsEnabled() && !File.ReadAllText(TaskFile).Contains(SecurityElement.Escape(exe), StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    public static bool IsSecureCopy(string exe) =>
        string.Equals(Path.GetFullPath(exe), Path.GetFullPath(SecureExe), StringComparison.OrdinalIgnoreCase);

    /// <summary>Copia o .exe em uso para a pasta protegida (a não ser que já seja ele) e devolve o caminho da cópia.</summary>
    public static string InstallSecureCopy(string exe, string? secureExe = null)
    {
        secureExe ??= SecureExe;
        if (string.Equals(Path.GetFullPath(exe), Path.GetFullPath(secureExe), StringComparison.OrdinalIgnoreCase)) return secureExe;
        Directory.CreateDirectory(Path.GetDirectoryName(secureExe)!);
        string tmp = secureExe + ".copy";
        File.Copy(exe, tmp, true);
        File.Move(tmp, secureExe, true);
        return secureExe;
    }

    /// <summary>Liga: copia o app para Arquivos de Programas e cria a tarefa apontando para a cópia.</summary>
    public static string? EnableSecure(string exe, string user)
    {
        try { return Enable(InstallSecureCopy(exe), user); }
        catch (Exception ex) { return "não foi possível copiar o app para " + SecureDir + ": " + ex.Message; }
    }

    /// <summary>Versões antigas criavam a tarefa apontando para o .exe onde ele estivesse: passa para a cópia protegida.</summary>
    public static void MigrateIfNeeded(string exe, string user)
    {
        if (!IsEnabled() || (File.Exists(SecureExe) && !PointsElsewhere(SecureExe))) return;
        EnableSecure(exe, user);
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
        // Na pasta protegida, não no %TEMP%: lá um programa comum poderia trocar o XML antes do schtasks ler
        string xml = Path.Combine(SecureDir, $"task-{Guid.NewGuid():N}.xml");
        try
        {
            Directory.CreateDirectory(SecureDir);
            File.WriteAllText(xml, BuildXml(exe, user, runLevel), Encoding.Unicode);
            return SchTasks($"/Create /TN \"{taskName}\" /XML \"{xml}\" /F");
        }
        catch (Exception ex) { return ex.Message; }
        finally { try { File.Delete(xml); } catch { } }
    }

    public static string? Disable(string taskName = TaskName)
    {
        string? err = SchTasks($"/Delete /TN \"{taskName}\" /F");
        // a cópia protegida só servia à tarefa (se for ela que está aberta, fica: o Windows não deixa apagar um .exe em uso)
        if (err == null && Environment.ProcessPath is string me && !IsSecureCopy(me))
        {
            try { File.Delete(SecureExe); } catch { }
            try { Directory.Delete(ExtractDir, true); } catch { }
        }
        return err;
    }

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
