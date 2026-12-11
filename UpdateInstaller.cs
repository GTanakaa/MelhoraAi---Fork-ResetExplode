using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;

namespace ResetExplode;

/// <summary>
/// Atualização em um clique. Baixa o .exe da release "latest" ao lado do atual, confere o SHA-256 publicado no SHA256SUMS.txt
/// da mesma release e troca os arquivos: o Windows deixa RENOMEAR um .exe em uso, então o atual vira "*.old" e o novo assume o
/// nome dele (mesmo caminho: atalhos e a tarefa de iniciar com o Windows continuam valendo). A versão nova apaga o "*.old" ao abrir.
/// Qualquer falha antes da troca não mexe no .exe atual.
/// </summary>
public static class UpdateInstaller
{
    private static string Base => $"https://github.com/{UpdateChecker.Repo}/releases/download/latest/";

    /// <summary>Nome do arquivo na release para este Windows (a de 32 bits tem nome próprio).</summary>
    public static string AssetName => Environment.Is64BitProcess ? "MelhoraAi.exe" : "MelhoraAi-x86.exe";

    public static string OldPath(string exe) => exe + ".old";
    public static string NewPath(string exe) => exe + ".new";

    /// <summary>Hash (minúsculo) do arquivo no formato do sha256sum: "&lt;hash&gt;  &lt;nome&gt;" por linha.</summary>
    public static string? HashFor(string sums, string name)
    {
        foreach (var line in sums.Split('\n'))
        {
            var parts = line.Trim().Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[1].Trim().TrimStart('*').Equals(name, StringComparison.OrdinalIgnoreCase)
                && parts[0].Length == 64 && parts[0].All(Uri.IsHexDigit))
                return parts[0].ToLowerInvariant();
        }
        return null;
    }

    public static string Sha256Of(string file)
    {
        using var s = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant();
    }

    /// <summary>Baixa e confere. Devolve o caminho do arquivo novo (ao lado do .exe), pronto para <see cref="Swap"/>.</summary>
    public static async Task<string> DownloadAsync(string exe, Action<double> progress, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("MelhoraAi-update");

        string? expected = HashFor(await http.GetStringAsync(Base + "SHA256SUMS.txt", ct), AssetName)
            ?? throw new InvalidOperationException("A página de download não traz o código de conferência (SHA-256) desta versão.");

        string tmp = NewPath(exe);
        try
        {
            using (var resp = await http.GetAsync(Base + AssetName, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? 0, done = 0;
                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, true);
                var buf = new byte[1 << 16];
                int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    done += n;
                    if (total > 0) progress((double)done / total);
                }
            }
            if (Sha256Of(tmp) != expected)
                throw new InvalidOperationException("O arquivo baixado não confere com o SHA-256 da página de download. Nada foi trocado; tente de novo mais tarde.");
            return tmp;
        }
        catch
        {
            try { File.Delete(tmp); } catch { }
            throw;
        }
    }

    /// <summary>Troca o .exe em uso pelo novo. Se o segundo passo falhar, desfaz o primeiro.</summary>
    public static void Swap(string exe, string downloaded)
    {
        string old = OldPath(exe);
        if (File.Exists(old)) File.Delete(old);
        File.Move(exe, old);
        try { File.Move(downloaded, exe); }
        catch { File.Move(old, exe); throw; }
    }

    /// <summary>Desfaz a troca (a versão nova não abriu).</summary>
    public static void Revert(string exe)
    {
        string old = OldPath(exe);
        if (!File.Exists(old)) return;
        if (File.Exists(exe)) File.Delete(exe);
        File.Move(old, exe);
    }

    /// <summary>Na versão nova: apaga a antiga e sobras de download. Pode falhar enquanto a antiga ainda fecha; tenta por alguns segundos.</summary>
    public static void CleanUp(string exe)
    {
        foreach (var f in new[] { OldPath(exe), NewPath(exe) })
            for (int i = 0; i < 20 && File.Exists(f); i++)
            {
                try { File.Delete(f); }
                catch { Thread.Sleep(500); }
            }
    }

    /// <summary>Abre a versão nova pedindo que ela espere esta fechar (senão a trava de "uma instância só" a faria desistir).</summary>
    public static void StartNew(string exe) =>
        Process.Start(new ProcessStartInfo(exe, $"--after-update {Environment.ProcessId}")
        { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) ?? "" });
}
