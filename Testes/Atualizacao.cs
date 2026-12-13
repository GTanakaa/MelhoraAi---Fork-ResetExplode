using System.Diagnostics;
using System.IO;
using ResetExplode;

namespace Testes;

internal static class Atualizacao
{
    public static void Run()
    {
        string sums = "a152c1a0549264ba055e04008207d4207e3bdb4d790a26239942a71a4f015d10  MelhoraAi.exe\r\n09a099ebb9b62486c35b374c3249c042ae1e23215ba80d4b1ebfc2fc73f7c4ae  MelhoraAi-x86.exe\r\n";
        T.Assert(UpdateInstaller.HashFor(sums, "MelhoraAi.exe") == "a152c1a0549264ba055e04008207d4207e3bdb4d790a26239942a71a4f015d10");
        T.Assert(UpdateInstaller.HashFor(sums, "MelhoraAi-x86.exe")!.StartsWith("09a099"));
        T.Assert(UpdateInstaller.HashFor(sums, "Outro.exe") == null && UpdateInstaller.HashFor("lixo", "MelhoraAi.exe") == null);
        T.Assert(UpdateInstaller.HashFor("A152C1A0549264BA055E04008207D4207E3BDB4D790A26239942A71A4F015D10 *MelhoraAi.exe", "MelhoraAi.exe")!.StartsWith("a152c1"));
        T.Assert(UpdateInstaller.AssetName == "MelhoraAi.exe");

        // Troca com o .exe "em uso": um ping.exe copiado e rodando faz o papel do app
        string dir = Path.Combine(Path.GetTempPath(), "melhoraai-swap-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
        string exe = Path.Combine(dir, "Melhora Aí.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), exe);
        var running = Process.Start(new ProcessStartInfo(exe, "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        Thread.Sleep(500);
        string nova = UpdateInstaller.NewPath(exe); File.WriteAllText(nova, "versao nova");
        T.Assert(UpdateInstaller.Sha256Of(nova) == Convert.ToHexString(System.Security.Cryptography.SHA256.HashData("versao nova"u8)).ToLowerInvariant());
        UpdateInstaller.Swap(exe, nova);
        T.Assert(File.ReadAllText(exe) == "versao nova" && File.Exists(UpdateInstaller.OldPath(exe)) && !File.Exists(nova), "troca com o exe rodando");
        T.Assert(!running.HasExited, "o processo antigo continua vivo");
        // desfazer (a nova não abriu)
        UpdateInstaller.Revert(exe);
        T.Assert(new FileInfo(exe).Length > 1000 && !File.Exists(UpdateInstaller.OldPath(exe)));
        // troca de novo e limpeza: com o antigo ainda rodando não dá para apagar; depois que fecha, apaga
        File.WriteAllText(nova, "versao nova"); UpdateInstaller.Swap(exe, nova);
        var t = Task.Run(() => UpdateInstaller.CleanUp(exe));
        Thread.Sleep(1500); T.Assert(File.Exists(UpdateInstaller.OldPath(exe)), "não apaga enquanto roda");
        running.Kill(); running.WaitForExit();
        t.Wait(); T.Assert(!File.Exists(UpdateInstaller.OldPath(exe)), "apagou depois de fechar");
        // falha no meio da troca: destino travado → volta ao original
        File.WriteAllText(nova, "x"); using (File.Open(nova, FileMode.Open, FileAccess.Read, FileShare.None))
        { try { UpdateInstaller.Swap(exe, nova); T.Fail("devia falhar"); } catch (IOException) { } }
        T.Assert(File.ReadAllText(exe) == "versao nova" && !File.Exists(UpdateInstaller.OldPath(exe)), "desfez a troca que falhou");
        Directory.Delete(dir, true);
    }
}
