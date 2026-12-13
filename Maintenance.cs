namespace ResetExplode;

/// <summary>
/// Manutenção mensal: uma vez a cada 30 dias, em segundo plano, confere o que dá para resolver (limpeza, driver de vídeo, chipset)
/// e avisa numa notificação só. Não faz nada sozinho: o aviso leva à página onde a pessoa decide.
/// </summary>
public static class Maintenance
{
    public static readonly TimeSpan Every = TimeSpan.FromDays(30);
    /// <summary>Na primeira vez, espera o PC ficar um tempo ligado (não disputa com o começo do Windows).</summary>
    public static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(10);
    /// <summary>Menos que isso para limpar não vale um aviso.</summary>
    public const long MinCleanBytes = 1L << 30;

    public static bool Due(DateTime? lastCheck, DateTime appStart, DateTime now) =>
        lastCheck is DateTime last ? now - last >= Every || last > now.AddDays(1) /* relógio voltou */ : now - appStart >= FirstDelay;

    /// <summary>O aviso, ou null quando não há nada a resolver. gpuDriver/chipset = versão nova disponível (null = em dia).</summary>
    public static AlertMsg? Build(long cleanBytes, string? gpuDriver, string? chipset)
    {
        var parts = new List<string>();
        if (cleanBytes >= MinCleanBytes) parts.Add($"{cleanBytes / 1073741824.0:0.0} GB de arquivos temporários para limpar");
        if (gpuDriver != null) parts.Add($"driver de vídeo {gpuDriver} disponível");
        if (chipset != null) parts.Add($"driver de chipset {chipset} disponível");
        if (parts.Count == 0) return null;
        bool drivers = gpuDriver != null || chipset != null;
        string where = drivers && cleanBytes >= MinCleanBytes ? "Clique para ver os drivers; a limpeza fica em MELHORA OTIMIZA."
                     : drivers ? "Clique para ver em MELHORA DRIVER." : "Clique para limpar em MELHORA OTIMIZA.";
        string text = char.ToUpper(parts[0][0]) + string.Join("; ", parts)[1..] + ". " + where;
        return new AlertMsg("Manutenção do mês", text, drivers ? "NavDriver" : "NavOptimize");
    }
}
