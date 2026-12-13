using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace ResetExplode;

public enum RepairOutcome { Ok, Repaired, NotFixed, Pending, Failed }

public sealed record RepairStep(string Tool, RepairOutcome Outcome, string Message);

/// <summary>
/// "Reparar o Windows": DISM (conserta a cópia de reparo do Windows, baixando do Windows Update) e depois SFC (confere os
/// arquivos do sistema contra essa cópia). São as ferramentas do próprio Windows; o app só roda, mostra o progresso e explica.
/// </summary>
public static class WindowsRepair
{
    private static string Sys(string exe) => Path.Combine(Environment.SystemDirectory, exe);

    public static async Task<RepairStep> DismAsync(Action<double> progress)
    {
        // /English: saída sempre em inglês (ASCII), para ler o progresso igual em qualquer Windows
        var (code, text) = await RunAsync(Sys("Dism.exe"), "/Online /Cleanup-Image /RestoreHealth /English", Encoding.Latin1, progress);
        return new("DISM", code == 0 ? RepairOutcome.Ok : RepairOutcome.Failed, DismMessage(code, text));
    }

    public static async Task<RepairStep> SfcAsync(Action<double> progress)
    {
        // com a saída redirecionada o SFC escreve em UTF-16, no idioma do Windows
        var (_, text) = await RunAsync(Sys("sfc.exe"), "/scannow", Encoding.Unicode, progress);
        var outcome = ClassifySfc(text);
        return new("SFC", outcome, SfcMessage(outcome, text));
    }

    /// <summary>Limpeza dos componentes (WinSxS): o que a tarefa StartComponentCleanup do Windows faz, sem esperar 30 dias. Sem /ResetBase.</summary>
    public static async Task<(int Code, string Message)> CleanupAsync(Action<double> progress)
    {
        var (code, text) = await RunAsync(Sys("Dism.exe"), "/Online /Cleanup-Image /StartComponentCleanup /English", Encoding.Latin1, progress);
        return (code, CleanupMessage(code, text));
    }

    internal static string CleanupMessage(int code, string text) => code switch
    {
        0 => "Limpeza concluída.",
        740 => "A limpeza precisa do app aberto como administrador.",
        _ => $"A limpeza terminou com erro 0x{code:X8}." + (LastLine(text) is { Length: > 0 } l ? " " + l : "") + " Reinicie o PC e tente de novo.",
    };

    /// <summary>"Liberou 2,3 GB" a partir do espaço livre antes e depois (outros programas também gravam, então é aproximado).</summary>
    internal static string Freed(long before, long after)
    {
        double gb = (after - before) / 1073741824.0;
        return gb >= 0.1 ? $"Liberou cerca de {gb:0.0} GB." : "Não havia quase nada para limpar.";
    }

    internal static string DismMessage(int code, string text) => code switch
    {
        0 => "A cópia de reparo do Windows está boa (o DISM conferiu e consertou o que precisava).",
        unchecked((int)0x800f081f) or unchecked((int)0x800f0906) or unchecked((int)0x800f0907) or unchecked((int)0x800f0950) =>
            "O DISM não conseguiu baixar os arquivos de reparo. Confira a internet e se o Windows Update funciona, e rode de novo.",
        unchecked((int)0x800f0915) or unchecked((int)0x800f0922) => "O DISM não terminou. Reinicie o PC e rode de novo.",
        740 => "O DISM precisa do app aberto como administrador.",
        _ => $"O DISM terminou com erro 0x{code:X8}." + (LastLine(text) is { Length: > 0 } l ? " " + l : ""),
    };

    /// <summary>Lê a frase final do SFC, em português ou inglês.</summary>
    internal static RepairOutcome ClassifySfc(string text)
    {
        bool Has(params string[] keys) => keys.Any(k => text.Contains(k, StringComparison.OrdinalIgnoreCase));
        if (Has("não encontrou nenhuma violação", "did not find any integrity violations")) return RepairOutcome.Ok;
        if (Has("não conseguiu corrigir", "unable to fix")) return RepairOutcome.NotFixed;
        if (Has("reparou", "successfully repaired")) return RepairOutcome.Repaired;
        if (Has("reparo do sistema pendente", "system repair pending")) return RepairOutcome.Pending;
        return RepairOutcome.Failed;
    }

    internal static string SfcMessage(RepairOutcome o, string text) => o switch
    {
        RepairOutcome.Ok => "Os arquivos do Windows estão inteiros: nenhum problema encontrado.",
        RepairOutcome.Repaired => "Havia arquivos do Windows corrompidos e eles foram consertados. Reinicie o PC para terminar.",
        RepairOutcome.NotFixed => "Há arquivos do Windows corrompidos que não puderam ser consertados. Reinicie e rode de novo; " +
                                  "se continuar, o caminho é reinstalar o Windows mantendo os arquivos (Configurações > Sistema > Recuperação).",
        RepairOutcome.Pending => "Há um reparo do Windows esperando o PC reiniciar. Reinicie e rode de novo.",
        _ => "O SFC não conseguiu terminar." + (LastLine(text) is { Length: > 0 } l ? " " + l : ""),
    };

    /// <summary>Percentuais que aparecem num pedaço da saída ("[====  45.3%  ]" do DISM, "45% concluída" do SFC).</summary>
    internal static IEnumerable<double> Percents(string chunk) =>
        Regex.Matches(chunk, @"(\d{1,3}(?:[.,]\d)?)\s?%").Select(m => double.Parse(m.Groups[1].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture))
             .Where(p => p <= 100);

    private static string LastLine(string text) =>
        text.Split('\r', '\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0 && !l.Contains('%')) ?? "";

    internal static async Task<(int Code, string Text)> RunAsync(string exe, string args, Encoding enc, Action<double> progress)
    {
        var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi)!;
        _ = p.StandardError.ReadToEndAsync();
        var sb = new StringBuilder();
        var dec = enc.GetDecoder(); // guarda meio caractere entre leituras (UTF-16)
        var buf = new byte[4096]; var chars = new char[8192];
        var s = p.StandardOutput.BaseStream;
        int n;
        while ((n = await s.ReadAsync(buf)) > 0)
        {
            int c = dec.GetChars(buf, 0, n, chars, 0);
            string chunk = new(chars, 0, c);
            sb.Append(chunk);
            if (Percents(chunk).LastOrDefault(-1) is var pct and >= 0) progress(pct);
        }
        await p.WaitForExitAsync();
        return (p.ExitCode, sb.ToString().Replace("\0", ""));
    }
}
