using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace ResetExplode;

/// <summary>App da Microsoft Store que vem com o Windows e pode sair sem afetar o sistema nem os jogos.</summary>
public sealed record PreinstalledInfo(string Package, string Name, string Description);

/// <summary>Uma linha do card "Apps pré-instalados".</summary>
public sealed class PreinstalledRow : INotifyPropertyChanged
{
    public PreinstalledInfo Info { get; init; } = null!;
    public List<string> FullNames { get; init; } = new();
    public string Name => Info.Name;
    public string Description => Info.Description;

    private bool _selected, _removed;
    private string _status = "";
    public bool Selected { get => _selected; set => Set(ref _selected, value); }
    public bool Removed { get => _removed; set { Set(ref _removed, value); OnChanged(nameof(CanSelect)); } }
    public bool CanSelect => !Removed;
    public string Status { get => _status; set => Set(ref _status, value); }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? p = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
    private void Set<T>(ref T field, T value, [CallerMemberName] string? p = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        OnChanged(p);
    }
}

/// <summary>
/// Apps pré-instalados que dá para remover. Lista fechada: só aparece o que está aqui. Xbox, Game Bar, Microsoft Store,
/// Fotos, Calculadora, Paint, Obter Ajuda (usado pelas soluções de problemas do Windows) e apps de driver nunca aparecem.
/// Remove só para o usuário atual; dá para reinstalar pela Microsoft Store.
/// </summary>
public static class PreinstalledApps
{
    public static readonly PreinstalledInfo[] Safe =
    [
        new("Microsoft.BingNews", "Notícias", "App de notícias do MSN."),
        new("Microsoft.BingWeather", "Clima", "App de previsão do tempo do MSN."),
        new("Microsoft.MicrosoftSolitaireCollection", "Microsoft Solitaire Collection", "Paciência e outros jogos de cartas, com anúncios."),
        new("Microsoft.MicrosoftOfficeHub", "Microsoft 365 (Office)", "Atalho para o Office na web. Não remove Word, Excel nem outros programas do Office instalados."),
        new("Microsoft.WindowsFeedbackHub", "Hub de Comentários", "Para enviar sugestões e erros à Microsoft."),
        new("Microsoft.WindowsMaps", "Mapas", "Mapas do Windows."),
        new("Microsoft.Todos", "Microsoft To Do", "Lista de tarefas. Remova só se não usa."),
        new("Microsoft.PowerAutomateDesktop", "Power Automate", "Automação de tarefas, voltado para empresas."),
        new("Clipchamp.Clipchamp", "Clipchamp", "Editor de vídeo."),
        new("Microsoft.ZuneVideo", "Filmes e TV", "Player e loja de filmes. Os vídeos passam a abrir em outro player."),
        new("Microsoft.549981C3F5F10", "Cortana", "Assistente que a Microsoft descontinuou."),
        new("Microsoft.SkypeApp", "Skype", "Encerrado pela Microsoft em 2025."),
        new("Microsoft.People", "Pessoas", "App de contatos que a Microsoft descontinuou."),
        new("microsoft.windowscommunicationsapps", "Email e Calendário", "App antigo, substituído pelo novo Outlook e encerrado pela Microsoft."),
        new("MicrosoftTeams", "Teams (chat pessoal)", "Chat do Windows 11 para contas pessoais. Não é o Teams de trabalho."),
        new("Microsoft.MixedReality.Portal", "Portal de Realidade Misturada", "Para óculos de realidade misturada, que a Microsoft descontinuou."),
        new("Microsoft.Microsoft3DViewer", "Visualizador 3D", "Abre modelos 3D."),
        new("Microsoft.MSPaint", "Paint 3D", "Descontinuado. O Paint normal continua."),
        new("Microsoft.Print3D", "Print 3D", "Preparava modelos para impressora 3D; descontinuado."),
        new("Microsoft.OneConnect", "Planos Móveis", "Para chip de celular em notebook."),
        new("Microsoft.YourPhone", "Vincular ao Celular", "Liga o celular ao PC e fica rodando em segundo plano. Remova se não usa."),
        new("Microsoft.OutlookForWindows", "Outlook (novo)", "E-mail. Remova só se não usa para e-mail."),
        new("Microsoft.Windows.DevHome", "Dev Home", "Painel para programadores; descontinuado."),
        new("Microsoft.Copilot", "Copilot", "Assistente de IA da Microsoft. Remova se não usa."),
    ];

    private const string King = "king.com.";

    /// <summary>O app, se for removível; null para tudo fora da lista. Jogos da King (Candy Crush...) vêm como propaganda.</summary>
    internal static PreinstalledInfo? Match(string package)
    {
        var known = Safe.FirstOrDefault(p => p.Package.Equals(package, StringComparison.OrdinalIgnoreCase));
        if (known != null) return known;
        if (!package.StartsWith(King, StringComparison.OrdinalIgnoreCase) || package.Length == King.Length) return null;
        string game = Regex.Replace(package[King.Length..], "(?<=[a-z])(?=[A-Z])", " ");
        return new(package, game, "Jogo da King que vem como propaganda.");
    }

    // Nome completo do pacote (Nome_Versão_Arquitetura_Recurso_Editora). Só isso vai para o PowerShell.
    private static readonly Regex FullName = new(@"^[A-Za-z0-9.\-]+_[0-9.]+_[A-Za-z0-9]+_[A-Za-z0-9.\-~]*_[a-z0-9]{13}$");

    /// <summary>Linhas "Nome|NomeCompleto|IsFramework|NonRemovable" do Get-AppxPackage → apps removíveis encontrados.</summary>
    internal static List<PreinstalledRow> Parse(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
              .Select(l => l.Split('|'))
              .Where(p => p.Length == 4 && !p[2].Equals("True", StringComparison.OrdinalIgnoreCase) && !p[3].Equals("True", StringComparison.OrdinalIgnoreCase)
                          && FullName.IsMatch(p[1]) && p[1].StartsWith(p[0] + "_", StringComparison.OrdinalIgnoreCase))
              .Select(p => (Info: Match(p[0]), Full: p[1]))
              .Where(x => x.Info != null)
              .GroupBy(x => x.Info!.Package, StringComparer.OrdinalIgnoreCase)
              .Select(g => new PreinstalledRow { Info = g.First().Info!, FullNames = g.Select(x => x.Full).ToList() })
              .OrderBy(r => r.Name, StringComparer.CurrentCulture)
              .ToList();

    public static async Task<List<PreinstalledRow>> ReadAsync()
    {
        var (_, output) = await PowerShellAsync(
            "Get-AppxPackage | ForEach-Object { '{0}|{1}|{2}|{3}' -f $_.Name, $_.PackageFullName, $_.IsFramework, $_.NonRemovable }");
        return Parse(output);
    }

    /// <summary>Remove o app para o usuário atual. null = removido; senão, o motivo.</summary>
    public static async Task<string?> RemoveAsync(PreinstalledRow row)
    {
        if (row.FullNames.Count == 0 || !row.FullNames.All(FullName.IsMatch)) return "nome de pacote inesperado";
        var (code, output) = await PowerShellAsync(string.Join("; ", row.FullNames.Select(f => $"Remove-AppxPackage -Package '{f}' -ErrorAction Stop")));
        if (code == 0) return null;
        string last = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? "";
        return last.Length > 0 ? last : $"código {code}";
    }

    /// <summary>Busca na Microsoft Store pelo nome do app, para reinstalar.</summary>
    public static string StoreSearch(PreinstalledInfo app) => "ms-windows-store://search/?query=" + Uri.EscapeDataString(app.Name);

    private static async Task<(int Code, string Output)> PowerShellAsync(string command)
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
