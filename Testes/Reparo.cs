using System.IO;
using System.Text;
using ResetExplode;

namespace Testes;

internal static class Reparo
{
    public static void Run()
    {
        T.Assert(WindowsRepair.Percents("[=====        10.0%           ]\r[======     12.4%   ]").SequenceEqual(new[] { 10.0, 12.4 }));
        T.Assert(WindowsRepair.Percents("Verificação 45% concluída.").Single() == 45 && WindowsRepair.Percents("Verificação 45,5 % concluída").Single() == 45.5);
        T.Assert(!WindowsRepair.Percents("sem número").Any() && !WindowsRepair.Percents("999%").Any());

        T.Assert(WindowsRepair.ClassifySfc("A Proteção de Recursos do Windows não encontrou nenhuma violação de integridade.") == RepairOutcome.Ok);
        T.Assert(WindowsRepair.ClassifySfc("Windows Resource Protection did not find any integrity violations.") == RepairOutcome.Ok);
        T.Assert(WindowsRepair.ClassifySfc("A Proteção de Recursos do Windows encontrou arquivos corrompidos e os reparou com êxito.") == RepairOutcome.Repaired);
        T.Assert(WindowsRepair.ClassifySfc("Windows Resource Protection found corrupt files and successfully repaired them.") == RepairOutcome.Repaired);
        T.Assert(WindowsRepair.ClassifySfc("A Proteção de Recursos do Windows encontrou arquivos corrompidos, mas não conseguiu corrigir alguns deles.") == RepairOutcome.NotFixed);
        T.Assert(WindowsRepair.ClassifySfc("Windows Resource Protection found corrupt files but was unable to fix some of them.") == RepairOutcome.NotFixed);
        T.Assert(WindowsRepair.ClassifySfc("Há um reparo do sistema pendente que exige reinicialização para ser concluído.") == RepairOutcome.Pending);
        T.Assert(WindowsRepair.ClassifySfc("Você precisa ser um administrador executando uma sessão de console") == RepairOutcome.Failed);
        T.Assert(WindowsRepair.SfcMessage(RepairOutcome.Failed, "Verificação 100% concluída.\r\nA Proteção de Recursos do Windows não pôde executar a operação solicitada.\r\n")
                 .EndsWith("não pôde executar a operação solicitada."));

        T.Assert(WindowsRepair.DismMessage(0, "").StartsWith("A cópia de reparo do Windows está boa"));
        T.Assert(WindowsRepair.DismMessage(unchecked((int)0x800f081f), "").Contains("não conseguiu baixar"));
        T.Assert(WindowsRepair.DismMessage(5, "Error: 5\r\n\r\nAccess is denied.\r\n") == "O DISM terminou com erro 0x00000005. Access is denied.");

        // saída em UTF-16, como a do SFC redirecionado (cmd /u imita): acentos certos e progresso lido
        var seen = new List<double>();
        var (code, text) = WindowsRepair.RunAsync(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/u /c echo Verificação 45% concluída & echo Proteção ok",
                                                  Encoding.Unicode, seen.Add).GetAwaiter().GetResult();
        T.Assert(code == 0 && text.Contains("Verificação 45% concluída") && text.Contains("Proteção ok") && seen.Contains(45), text);

        // limpeza dos componentes (WinSxS)
        T.Assert(WindowsRepair.CleanupMessage(0, "") == "Limpeza concluída.");
        T.Assert(WindowsRepair.CleanupMessage(740, "").Contains("administrador"));
        T.Assert(WindowsRepair.CleanupMessage(unchecked((int)0x800f0806), "Error: 0x800f0806\r\n\r\nThe operation could not be completed due to pending operations.\r\n")
                 == "A limpeza terminou com erro 0x800F0806. The operation could not be completed due to pending operations. Reinicie o PC e tente de novo.");
        T.Assert(WindowsRepair.Freed(10L << 30, (long)(12.34 * 1073741824)) == "Liberou cerca de 2,3 GB.");
        T.Assert(WindowsRepair.Freed(10L << 30, (10L << 30) + (50L << 20)) == "Não havia quase nada para limpar.");
        T.Assert(WindowsRepair.Freed(10L << 30, 9L << 30) == "Não havia quase nada para limpar.", "espaço diminuiu (outro programa gravou)");
    }
}
