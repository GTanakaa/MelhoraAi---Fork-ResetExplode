using System.Management;

namespace ResetExplode;

public enum RestoreOutcome { Created, RecentExists, ProtectionOff, Failed }

public sealed record RestoreResult(RestoreOutcome Outcome, DateTime? When, string Message);

/// <summary>
/// Ponto de restauração do Windows (Proteção do Sistema), só quando o usuário pede. Usa a classe WMI SystemRestore.
/// O Windows cria no máximo um a cada 24 h (pedidos antes disso "dão certo" mas não criam nada), então o app confere
/// o último ponto antes e depois. Não liga a Proteção do Sistema sozinho: só indica onde ligar.
/// </summary>
public static class RestorePoint
{
    public static readonly TimeSpan WindowsMinGap = TimeSpan.FromHours(24);

    /// <summary>Data do ponto de restauração mais recente, ou null se não houver nenhum (ou não der para ler).</summary>
    public static DateTime? Latest()
    {
        try
        {
            using var s = new ManagementObjectSearcher(@"root\default", "SELECT CreationTime FROM SystemRestore");
            DateTime? best = null;
            foreach (ManagementObject o in s.Get())
                using (o)
                    if (o["CreationTime"] is string t)
                    {
                        var d = ManagementDateTimeConverter.ToDateTime(t);
                        if (best == null || d > best) best = d;
                    }
            return best;
        }
        catch { return null; }
    }

    /// <summary>Decide sem tocar no sistema: um ponto recente já serve para desfazer o que vier depois dele.</summary>
    public static bool IsRecent(DateTime? latest, DateTime now) => latest is DateTime l && now - l < WindowsMinGap && l <= now.AddMinutes(5);

    public static string Ago(DateTime when, DateTime now)
    {
        var d = now - when;
        return d.TotalMinutes < 1 ? "agora há pouco" : d.TotalHours < 1 ? $"há {d.TotalMinutes:0} min" : d.TotalDays < 1 ? $"há {d.TotalHours:0} h" : $"há {d.TotalDays:0} dia(s)";
    }

    /// <summary>Cria um ponto (demora de alguns segundos a 1 minuto). Rode fora da thread da tela.</summary>
    public static RestoreResult Create(string description)
    {
        var now = DateTime.Now;
        var before = Latest();
        if (IsRecent(before, now))
            return new(RestoreOutcome.RecentExists, before,
                $"Já existe um ponto de restauração de {before:dd/MM HH:mm} ({Ago(before!.Value, now)}). O Windows só cria um a cada 24 h; " +
                "ele serve para voltar a como estava antes dos ajustes feitos depois dele.");
        uint code;
        try
        {
            using var sr = new ManagementClass(@"root\default", "SystemRestore", null);
            // 12 = MODIFY_SETTINGS, 100 = BEGIN_SYSTEM_CHANGE
            code = Convert.ToUInt32(sr.InvokeMethod("CreateRestorePoint", new object[] { description, 12u, 100u }));
        }
        catch (Exception ex) { return new(RestoreOutcome.Failed, null, "Não foi possível criar o ponto de restauração: " + ex.Message); }

        var after = Latest();
        if (code == 0 && after != null && after != before)
            return new(RestoreOutcome.Created, after, $"Ponto de restauração criado ({after:dd/MM HH:mm}).");
        // 1058 = serviço desativado; sem ponto novo e sem erro claro quase sempre é a Proteção do Sistema desligada
        if (code is 1058 or 0x80070422 || (code == 0 && after == before))
            return new(RestoreOutcome.ProtectionOff, null,
                "A Proteção do Sistema está desligada no disco do Windows, então não há como criar pontos de restauração. " +
                "Para ligar: Proteção do Sistema → escolha o disco C: → Configurar → Ativar proteção do sistema.");
        return new(RestoreOutcome.Failed, null, $"O Windows não criou o ponto de restauração (código {code}).");
    }
}
