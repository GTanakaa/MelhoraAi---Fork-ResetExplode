using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ResetExplode;

/// <summary>Atualizador de terceiros que pode ficar em Manual: ele continua atualizando pelas próprias tarefas agendadas.</summary>
public sealed record UpdaterInfo(string Pattern, string Name, string Description);

/// <summary>Uma linha do card "Atualizadores em segundo plano".</summary>
public sealed class ServiceRow : INotifyPropertyChanged
{
    public string Service { get; init; } = "";
    public UpdaterInfo Info { get; init; } = null!;
    public string Name => Info.Name;
    public string Description => Info.Description;
    /// <summary>Inicia sozinho com o Windows (Automático ou Automático atrasado).</summary>
    public bool IsAuto { get; init; }
    /// <summary>Foi passado para Manual por aqui: dá para desfazer.</summary>
    public bool HasBackup { get; init; }
    public string State => IsAuto ? "Inicia com o Windows" : "Manual (passado por aqui)";
    public string Action => IsAuto ? "PASSAR PARA MANUAL" : "DESFAZER";
    public bool HasAction => IsAuto || HasBackup;

    private string _status = "";
    public string Status { get => _status; set { if (_status == value) return; _status = value; OnChanged(); } }
    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? p = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
}

/// <summary>
/// Atualizadores de terceiros que iniciam com o Windows. Lista fechada: só serviços que (1) só servem para atualizar o
/// programa e (2) continuam atualizando em Manual, porque o programa tem tarefa agendada própria que roda o atualizador.
/// Antivírus, VPN, backup, acesso remoto, drivers e serviços do Windows nunca aparecem.
/// </summary>
public static class BackgroundServices
{
    public static readonly UpdaterInfo[] Safe =
    [
        new(@"gupdate", "Google Update", "Atualizador do Google Chrome (versão antiga)."),
        new(@"GoogleUpdaterService[0-9.]*", "Google Updater", "Atualizador do Google Chrome."),
        new(@"GoogleUpdaterInternalService[0-9.]*", "Google Updater (interno)", "Parte do atualizador do Google Chrome."),
        new(@"brave", "Brave Update", "Atualizador do navegador Brave."),
        new(@"dbupdate", "Dropbox Update", "Atualizador do Dropbox."),
        new(@"AdobeARMservice", "Adobe Acrobat Update", "Atualizador do Adobe Acrobat e do Reader."),
    ];

    internal static UpdaterInfo? Match(string service) =>
        Safe.FirstOrDefault(u => Regex.IsMatch(service, $"^(?:{u.Pattern})$", RegexOptions.IgnoreCase));

    /// <summary>
    /// Serviços da lista que iniciam com o Windows, mais os que passamos para Manual (para desfazer).
    /// services = (nome, StartMode do WMI). backup = nome → modo original.
    /// </summary>
    internal static List<ServiceRow> Build(IEnumerable<(string Name, string StartMode)> services, IReadOnlyDictionary<string, string> backup) =>
        services.Select(s => (s.Name, s.StartMode, Info: Match(s.Name)))
                .Where(s => s.Info != null)
                .Select(s => new ServiceRow
                {
                    Service = s.Name, Info = s.Info!,
                    IsAuto = s.StartMode.Equals("Auto", StringComparison.OrdinalIgnoreCase),
                    HasBackup = backup.Keys.Contains(s.Name, StringComparer.OrdinalIgnoreCase),
                })
                .Where(r => r.HasAction)
                .OrderBy(r => r.Name, StringComparer.CurrentCulture)
                .ToList();

    /// <summary>Todos os serviços: nome, StartMode ("Auto", "Manual"...) e se o automático é atrasado.</summary>
    public static List<(string Name, string StartMode, bool Delayed)> Read()
    {
        var list = new List<(string, string, bool)>();
        using var s = new ManagementObjectSearcher("SELECT Name, StartMode, DelayedAutoStart FROM Win32_Service");
        foreach (ManagementObject o in s.Get())
            list.Add((o["Name"]?.ToString() ?? "", o["StartMode"]?.ToString() ?? "", o["DelayedAutoStart"] is true));
        return list;
    }

    /// <summary>Passa para Manual. null = feito; senão, o motivo.</summary>
    public static Task<string?> SetManualAsync(string service) => ConfigAsync(service, "demand");

    /// <summary>Volta ao modo original ("auto" ou "delayed-auto").</summary>
    public static Task<string?> RestoreAsync(string service, string mode) =>
        mode is "auto" or "delayed-auto" ? ConfigAsync(service, mode) : Task.FromResult<string?>("modo original desconhecido");

    private static async Task<string?> ConfigAsync(string service, string start)
    {
        // Só nomes da lista chegam ao sc.exe.
        if (Match(service) == null || !Regex.IsMatch(service, @"^[A-Za-z0-9._\-]+$")) return "serviço fora da lista";
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"), $"config \"{service}\" start= {start}")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi)!;
        await p.StandardOutput.ReadToEndAsync();
        await p.WaitForExitAsync();
        return Message(p.ExitCode);
    }

    internal static string? Message(int code) => code switch
    {
        0 => null,
        1060 => "o serviço não existe mais (o programa foi atualizado ou removido)",
        5 => "acesso negado (precisa do app aberto como administrador)",
        _ => $"erro {code}",
    };
}
