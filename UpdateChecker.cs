using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace ResetExplode;

public sealed record UpdateInfo(string Sha, string Url, DateTime Published);

/// <summary>
/// Confere se há versão nova na página de downloads do GitHub. A release "latest" é refeita a cada envio para a main (veja
/// .github/workflows/publicar.yml) e aponta para o commit dela; o .exe sabe de qual commit veio (o SDK grava no InformationalVersion).
/// Só avisa quando o GitHub confirma que o commit da release vem DEPOIS do commit deste .exe: um .exe gerado de código ainda não
/// enviado (commit que o GitHub não conhece) nunca recebe aviso falso.
/// </summary>
public static class UpdateChecker
{
    public const string Repo = "GTanakaa/MelhoraAi---Fork-ResetExplode";
    public const string DownloadPage = $"https://github.com/{Repo}/releases/latest";

    private static string? Informational =>
        typeof(UpdateChecker).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

    /// <summary>"0.18.0" (sem o commit).</summary>
    public static string Version => (Informational ?? "").Split('+')[0];

    /// <summary>Commit deste .exe, ou null se ele foi gerado fora de um repositório git.</summary>
    public static string? BuildSha => ShaOf(Informational);

    public static string? ShaOf(string? informational)
    {
        int i = informational?.IndexOf('+') ?? -1;
        if (i < 0) return null;
        string sha = informational![(i + 1)..];
        return sha.Length >= 7 && sha.All(Uri.IsHexDigit) ? sha.ToLowerInvariant() : null;
    }

    /// <summary>Lê a release (JSON da API). target_commitish é o commit quando a release foi criada com --target &lt;sha&gt;.</summary>
    public static UpdateInfo? ParseRelease(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        if (r.ValueKind != JsonValueKind.Object || r.TryGetProperty("draft", out var d) && d.GetBoolean()) return null;
        string? sha = r.TryGetProperty("target_commitish", out var t) ? t.GetString() : null;
        string url = r.TryGetProperty("html_url", out var u) ? u.GetString() ?? DownloadPage : DownloadPage;
        DateTime when = r.TryGetProperty("published_at", out var p) && p.ValueKind == JsonValueKind.String ? p.GetDateTime() : DateTime.MinValue;
        return sha != null && ShaOf("x+" + sha) is { } s ? new UpdateInfo(s, url, when) : null;
    }

    /// <summary>Resposta de compare/{deste .exe}...{da release}: "ahead" = a release tem commits que este .exe não tem.</summary>
    public static bool ReleaseIsNewer(string compareJson)
    {
        using var doc = JsonDocument.Parse(compareJson);
        return doc.RootElement.TryGetProperty("status", out var s) && s.GetString() == "ahead";
    }

    /// <summary>Versão nova disponível, ou null (em dia, sem página de download ou .exe de código não enviado). Sem internet ou GitHub fora do ar: exceção.</summary>
    public static async Task<UpdateInfo?> CheckAsync(string? mySha, CancellationToken ct = default)
    {
        if (mySha == null) return null;
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("MelhoraAi-update-check");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

        using var rel = await http.GetAsync($"https://api.github.com/repos/{Repo}/releases/tags/latest", ct);
        if (rel.StatusCode == System.Net.HttpStatusCode.NotFound) return null; // ainda não há página de download
        rel.EnsureSuccessStatusCode();
        var info = ParseRelease(await rel.Content.ReadAsStringAsync(ct));
        if (info == null || info.Sha.StartsWith(mySha) || mySha.StartsWith(info.Sha)) return null;

        using var cmp = await http.GetAsync($"https://api.github.com/repos/{Repo}/compare/{mySha}...{info.Sha}", ct);
        if (cmp.StatusCode == System.Net.HttpStatusCode.NotFound) return null; // este .exe veio de um commit que não está no GitHub
        cmp.EnsureSuccessStatusCode();
        return ReleaseIsNewer(await cmp.Content.ReadAsStringAsync(ct)) ? info : null;
    }
}
