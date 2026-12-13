using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;

namespace ResetExplode;

/// <summary>Um item da limpeza de disco. Roots vazio + RecycleBin = lixeira.</summary>
public sealed class CleanCategory : INotifyPropertyChanged
{
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public string[] Roots { get; init; } = Array.Empty<string>();
    public TimeSpan MinAge { get; init; }
    public bool RecycleBin { get; init; }

    private bool _selected;
    public bool Selected
    {
        get => _selected;
        set { _selected = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Selected))); }
    }

    private long _bytes = -1;
    /// <summary>-1 = ainda não medido.</summary>
    public long Bytes
    {
        get => _bytes;
        set { _bytes = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SizeText))); }
    }
    public string SizeText => _bytes < 0 ? "…" : _bytes == 0 ? "vazio" : DriveCard.Fmt(_bytes);
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed record CleanResult(long Freed, int Files, int Skipped);

/// <summary>
/// Limpeza de disco. Segurança: só apaga ARQUIVOS dentro das pastas conhecidas de cada item, nunca segue atalhos de pasta
/// (junções/links simbólicos, que poderiam apontar para fora), pula o que estiver em uso e recusa pastas suspeitas
/// (raiz do disco, Windows, perfil do usuário), caso uma variável de ambiente esteja estranha.
/// </summary>
public static class DiskCleaner
{
    public static List<CleanCategory> Categories()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string localLow = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow");
        string progData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return new CleanCategory[]
        {
            new() { Key = "temp", Title = "Arquivos temporários", Selected = true, MinAge = TimeSpan.FromDays(7),
                    // 7 dias, como a Limpeza de Disco do Windows: instaladores esperando reiniciar deixam arquivos soltos aqui
                    Detail = "Sobras de instaladores e programas, com mais de 7 dias (os recentes ficam, podem estar em uso).",
                    Roots = new[] { Path.GetTempPath(), Path.Combine(win, "Temp") } },
            new() { Key = "wu", Title = "Restos do Windows Update", Selected = true, MinAge = TimeSpan.FromDays(1),
                    Detail = "Arquivos de atualizações que já foram instaladas. Se precisar, o Windows baixa de novo.",
                    Roots = new[] { Path.Combine(win, "SoftwareDistribution", "Download") } },
        }
        .Concat(Shaders(local, localLow, progData).Where(c => c.Key == "shaders-dx" || c.Roots.Any(Directory.Exists))) // só fabricantes deste PC
        .Concat(new CleanCategory[]
        {
            new() { Key = "recycle", Title = "Lixeira", RecycleBin = true,
                    Detail = "Apaga de vez o que está na lixeira, em todos os discos. Não dá para desfazer." },
        }).ToList();
    }

    private const string ShaderHint = "Limpe se os jogos começaram a engasgar depois de atualizar o driver ou trocar de placa. " +
                                      "Nas primeiras partidas depois disso os jogos montam o cache de novo e podem engasgar um pouco.";

    /// <summary>Cache de shaders separado por quem o cria: o do Windows (DirectX) e o de cada fabricante de placa.</summary>
    private static IEnumerable<CleanCategory> Shaders(string local, string localLow, string progData) => new CleanCategory[]
    {
        new() { Key = "shaders-dx", Title = "Cache de shaders do DirectX (Windows)", Detail = ShaderHint,
                Roots = new[] { Path.Combine(local, "D3DSCache") } },
        new() { Key = "shaders-nvidia", Title = "Cache de shaders da NVIDIA", Detail = ShaderHint,
                Roots = new[]
                {
                    Path.Combine(local, "NVIDIA", "DXCache"), Path.Combine(local, "NVIDIA", "GLCache"),
                    Path.Combine(localLow, "NVIDIA", "PerDriverVersion", "DXCache"), Path.Combine(localLow, "NVIDIA", "PerDriverVersion", "GLCache"),
                    Path.Combine(progData, "NVIDIA Corporation", "NV_Cache"),
                } },
        new() { Key = "shaders-amd", Title = "Cache de shaders da AMD", Detail = ShaderHint,
                Roots = new[]
                {
                    Path.Combine(local, "AMD", "DxCache"), Path.Combine(local, "AMD", "DxcCache"), Path.Combine(local, "AMD", "Dx9Cache"),
                    Path.Combine(local, "AMD", "VkCache"), Path.Combine(local, "AMD", "GLCache"),
                } },
        new() { Key = "shaders-intel", Title = "Cache de shaders da Intel", Detail = ShaderHint,
                Roots = new[] { Path.Combine(localLow, "Intel", "ShaderCache") } },
    };

    /// <summary>Recusa raiz de disco, a pasta do Windows, o perfil e as pastas de dados inteiras: só subpastas específicas.</summary>
    public static bool IsSafeRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root)) return false;
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (Path.GetPathRoot(full)?.TrimEnd('\\').Equals(full, StringComparison.OrdinalIgnoreCase) != false) return false;
        foreach (var f in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.LocalApplicationData,
                                  Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData,
                                  Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.System })
        {
            string p = Environment.GetFolderPath(f);
            if (p.Length > 0 && Path.TrimEndingDirectorySeparator(p).Equals(full, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return full.Count(c => c == '\\') >= 2; // pelo menos C:\pasta\subpasta
    }

    /// <summary>Arquivos que podem sair: dentro da pasta, sem passar por atalhos de pasta, com a idade mínima.</summary>
    private static IEnumerable<FileInfo> Eligible(string root, TimeSpan minAge, DateTime nowUtc)
    {
        if (!IsSafeRoot(root) || !Directory.Exists(root)) yield break;
        var start = new DirectoryInfo(root);
        if (start.Attributes.HasFlag(FileAttributes.ReparsePoint)) yield break;
        var stack = new Stack<DirectoryInfo>();
        stack.Push(start);
        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            FileSystemInfo[] items;
            try { items = dir.GetFileSystemInfos(); } catch { continue; }
            foreach (var it in items)
            {
                if (it.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue; // junção ou link: nunca segue nem apaga
                if (it is DirectoryInfo d) stack.Push(d);
                else if (it is FileInfo f && nowUtc - f.LastWriteTimeUtc >= minAge) yield return f;
            }
        }
    }

    /// <summary>Cada pasta uma vez só, mesmo escrita de jeitos diferentes (ex.: %TEMP% = C:\Windows\Temp, com ou sem a barra final).</summary>
    private static IEnumerable<string> UniqueRoots(CleanCategory c) =>
        c.Roots.Where(r => !string.IsNullOrWhiteSpace(r) && Path.IsPathFullyQualified(r))
               .Select(r => Path.TrimEndingDirectorySeparator(Path.GetFullPath(r)))
               .Distinct(StringComparer.OrdinalIgnoreCase);

    public static long Measure(CleanCategory c, DateTime nowUtc)
    {
        if (c.RecycleBin) return RecycleBinSize();
        long total = 0;
        foreach (var r in UniqueRoots(c))
            foreach (var f in Eligible(r, c.MinAge, nowUtc))
                try { total += f.Length; } catch { }
        return total;
    }

    public static CleanResult Clean(CleanCategory c, DateTime nowUtc)
    {
        if (c.RecycleBin)
        {
            long size = RecycleBinSize();
            if (size == 0) return new(0, 0, 0); // lixeira vazia: o Windows devolve erro se pedir para esvaziar
            return SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4) >= 0 ? new(size, 0, 0) : new(0, 0, 1); // sem confirmação/progresso/som
        }
        long freed = 0; int files = 0, skipped = 0;
        foreach (var r in UniqueRoots(c))
        {
            foreach (var f in Eligible(r, c.MinAge, nowUtc).ToList())
            {
                try
                {
                    long len = f.Length;
                    if (f.IsReadOnly) f.IsReadOnly = false;
                    f.Delete();
                    freed += len; files++;
                }
                catch { skipped++; } // em uso ou sem permissão: fica para a próxima
            }
            RemoveEmptyDirs(r);
        }
        return new(freed, files, skipped);
    }

    /// <summary>Apaga subpastas que ficaram vazias (nunca a pasta do item, nem atalhos de pasta).</summary>
    private static void RemoveEmptyDirs(string root)
    {
        if (!IsSafeRoot(root) || !Directory.Exists(root)) return;
        void Walk(DirectoryInfo d, bool isRoot)
        {
            DirectoryInfo[] subs;
            try { subs = d.GetDirectories(); } catch { return; }
            foreach (var s in subs)
                if (!s.Attributes.HasFlag(FileAttributes.ReparsePoint)) Walk(s, false);
            if (!isRoot)
                try { if (!d.EnumerateFileSystemInfos().Any()) d.Delete(); } catch { }
        }
        Walk(new DirectoryInfo(root), true);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHQueryRecycleBin(string? root, IntPtr info);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? root, uint flags);

    /// <summary>SHQUERYRBINFO = { DWORD cbSize; __int64 i64Size; __int64 i64NumItems }: 24 bytes em 64 bits, 20 em 32 (empacotada).</summary>
    public static long RecycleBinSize()
    {
        int size = Environment.Is64BitProcess ? 24 : 20, sizeOffset = Environment.Is64BitProcess ? 8 : 4;
        IntPtr buf = Marshal.AllocHGlobal(size);
        try
        {
            for (int i = 0; i < size; i++) Marshal.WriteByte(buf, i, 0);
            Marshal.WriteInt32(buf, size);
            return SHQueryRecycleBin(null, buf) == 0 ? Marshal.ReadInt64(buf, sizeOffset) : 0;
        }
        finally { Marshal.FreeHGlobal(buf); }
    }
}
