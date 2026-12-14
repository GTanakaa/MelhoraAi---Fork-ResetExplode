using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ResetExplode;

public sealed record BenchRun(DateTime Date, double? Multi, double? Single, bool Sustained, string Cpu);

/// <summary>Resultado dos benchmarks de jogo (Test = "gpu", "sim" ou "mem"). Score é usado para a barra do histórico.</summary>
public sealed record BenchRecord(DateTime Date, string Test, double Score, string Summary);

/// <summary>Programa extra que abre antes do jogo (ex.: ferramenta de comando/monitoramento) e pode fechar junto com ele.</summary>
public sealed class HelperProgram
{
    public string Path { get; set; } = "";
    public string Args { get; set; } = "";
    public bool CloseWithGame { get; set; } = true;
    public string Display => System.IO.Path.GetFileName(Path) + (string.IsNullOrWhiteSpace(Args) ? "" : " " + Args);
}

/// <summary>Perfil de um jogo na aba MELHORA JOGOS: desempenho, argumentos de gráficos e programas auxiliares.</summary>
public sealed class GameProfile
{
    public string Priority { get; set; } = "normal";   // normal | above | high
    public bool HighPerfPlan { get; set; }
    public bool GpuHigh { get; set; }
    public bool DisableFso { get; set; }
    public string? ExePath { get; set; }
    public string WinMode { get; set; } = "default";   // default | full | borderless | window
    public string Res { get; set; } = "default";       // default | 1280x720 | 1920x1080 | 2560x1440 | 3840x2160
    public int Hz { get; set; }                        // 0 = não definir
    public string Style { get; set; } = "source";      // source | unity | unreal
    public string Extra { get; set; } = "";
    public List<HelperProgram> Helpers { get; set; } = new();
}

/// <summary>Jogo adicionado à mão (qualquer .exe).</summary>
public sealed class CustomGame
{
    public string Name { get; set; } = "";
    public string Exe { get; set; } = "";
    public string Args { get; set; } = "";
}

/// <summary>Configurações em %AppData%\ResetExplode. A chave da API é cifrada com DPAPI (só este usuário do Windows a lê).</summary>
public sealed class AppSettings
{
    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ResetExplode");
    private static string FilePath => Path.Combine(Folder, "settings.json");

    public string? HowManyFpsKeyProtected { get; set; }

    // MELHORA BENCH: últimos resultados (mais recente primeiro)
    public List<BenchRun> BenchRuns { get; set; } = new();
    public List<BenchRecord> BenchRecords { get; set; } = new();
    // Sessão de jogo: últimas sessões (para antes/depois)
    public List<GameSessionRecord> GameSessions { get; set; } = new();
    /// <summary>Ajustes aplicados pelo app (para o antes/depois da Sessão de jogo). Só os 60 mais recentes.</summary>
    public List<ChangeRecord> Changes { get; set; } = new();
    /// <summary>Resultado do último "Reparar o Windows" (data e frase), para mostrar na página Quedas e reinícios.</summary>
    public string? LastRepair { get; set; }
    /// <summary>DNS original da conexão, guardado na primeira troca pelo "DNS mais rápido" (null = nunca trocou).</summary>
    public DnsBackup? DnsBackup { get; set; }
    /// <summary>Apps pré-instalados removidos por aqui (nome do pacote), para mostrar REINSTALAR até voltarem.</summary>
    public List<string> RemovedApps { get; set; } = new();
    /// <summary>Atualizadores passados para Manual por aqui: serviço → modo original ("auto" ou "delayed-auto").</summary>
    public Dictionary<string, string> ServiceBackup { get; set; } = new();
    /// <summary>Modo da Otimização de Entrega antes da troca pelo app (null = nunca trocou).</summary>
    public string? DoBackup { get; set; }
    // Modo jogo automático: aplica o perfil do jogo quando ele abre por qualquer caminho
    public bool AutoGameMode { get; set; }
    /// <summary>Plano de energia a devolver se o app fechar no meio de um jogo com o Modo jogo ativo.</summary>
    public string? GameModePrevPlan { get; set; }
    /// <summary>O aviso "continua perto do relógio" já apareceu uma vez.</summary>
    public bool TrayHintShown { get; set; }
    // Alertas em segundo plano
    public bool AlertsEnabled { get; set; } = true;
    /// <summary>Manutenção mensal: avisa uma vez por mês o que há para limpar e drivers novos (só avisa, não faz nada sozinha).</summary>
    public bool MaintenanceEnabled { get; set; } = true;
    public DateTime? MaintenanceCheckedAt { get; set; }
    /// <summary>Criar ponto de restauração antes de aplicar ajustes do Windows. Opcional, desligado por padrão.</summary>
    public bool RestoreBeforeTweaks { get; set; }
    /// <summary>Até quando o registro de eventos já foi conferido (quedas e erros de hardware novos são os depois disso).</summary>
    public DateTime? AlertsCheckedAt { get; set; }
    /// <summary>Discos já avisados, por "série|estado": avisa de novo só se o estado piorar.</summary>
    public List<string> AlertedDisks { get; set; } = new();
    // Aviso de versão nova (GitHub)
    public bool CheckUpdates { get; set; } = true;
    public string? UpdateNotifiedSha { get; set; }

    // MELHORA OTIMIZA: valores originais dos ajustes do Windows antes da primeira alteração ("<ausente>" = não existia)
    public Dictionary<string, string?> TweakBackup { get; set; } = new();
    /// <summary>ComDB original (reservas de números COM) antes da primeira "liberação".</summary>
    public byte[]? ComDbBackup { get; set; }
    /// <summary>Programas de inicialização removidos, para "Restaurar removidos".</summary>
    public List<StartupBackup> StartupRemoved { get; set; } = new();

    // MELHORA JOGOS
    public Dictionary<string, GameProfile> GameProfiles { get; set; } = new();
    public List<CustomGame> CustomGames { get; set; } = new();

    // Aparência
    public bool LightTheme { get; set; }

    // Overlay
    public string OverlayCorner { get; set; } = "TL";
    public double OverlayScale { get; set; } = 1.0;
    /// <summary>Itens escolhidos para o overlay (chaves de OverlayMetrics); null = padrão.</summary>
    public List<string>? OverlayItems { get; set; }

    [System.Text.Json.Serialization.JsonIgnore] // nunca gravar a chave em texto puro
    public string? HowManyFpsKey
    {
        get
        {
            if (string.IsNullOrEmpty(HowManyFpsKeyProtected)) return null;
            try
            {
                var bytes = ProtectedData.Unprotect(Convert.FromBase64String(HowManyFpsKeyProtected), null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(bytes);
            }
            catch { return null; }
        }
        set
        {
            HowManyFpsKeyProtected = string.IsNullOrWhiteSpace(value)
                ? null
                : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value.Trim()), null, DataProtectionScope.CurrentUser));
        }
    }

    private static readonly object SaveLock = new();

    /// <summary>
    /// Lê as configurações. Se o arquivo estiver quebrado (ex.: o PC desligou no meio de uma gravação antiga), guarda uma cópia
    /// dele em settings.bad.json e usa a versão anterior (settings.json.bak), para não perder os backups de "Restaurar".
    /// </summary>
    public static AppSettings Load() => Load(FilePath);

    internal static AppSettings Load(string path)
    {
        string bak = path + ".bak";
        if (TryRead(path) is { } s) return s;
        if (File.Exists(path))
            try { File.Copy(path, Path.ChangeExtension(path, ".bad.json"), true); } catch { }
        return TryRead(bak) ?? new AppSettings();
    }

    private static AppSettings? TryRead(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) : null; }
        catch { return null; }
    }

    /// <summary>Grava num arquivo temporário e só então troca pelo atual: uma queda no meio nunca deixa settings.json pela metade.</summary>
    public void Save() => Save(FilePath);

    internal void Save(string path)
    {
        lock (SaveLock)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string tmp = path + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(fs, this, new JsonSerializerOptions { WriteIndented = true });
                fs.Flush(flushToDisk: true);
            }
            if (File.Exists(path)) File.Replace(tmp, path, path + ".bak", ignoreMetadataErrors: true);
            else File.Move(tmp, path);
        }
    }
}
