using System.Diagnostics;
using System.IO;
using ResetExplode;

namespace Testes;

internal static class Limpeza
{
    public static void Run()
    {
        T.Assert(!DiskCleaner.IsSafeRoot(@"C:\") && !DiskCleaner.IsSafeRoot("C:") && !DiskCleaner.IsSafeRoot("") && !DiskCleaner.IsSafeRoot(@"pasta\relativa"));
        foreach (var f in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.System })
            T.Assert(!DiskCleaner.IsSafeRoot(Environment.GetFolderPath(f)) && !DiskCleaner.IsSafeRoot(Environment.GetFolderPath(f) + "\\"), f.ToString());
        T.Assert(!DiskCleaner.IsSafeRoot(@"C:\Users"));  // só um nível
        T.Assert(DiskCleaner.IsSafeRoot(@"C:\Windows\Temp") && DiskCleaner.IsSafeRoot(Path.GetTempPath()));

        string box = Path.Combine(Path.GetTempPath(), "melhoraai-clean-" + Guid.NewGuid().ToString("N"));
        string root = Path.Combine(box, "cache"), outside = Path.Combine(box, "fora");
        Directory.CreateDirectory(Path.Combine(root, "sub", "vazia")); Directory.CreateDirectory(outside);
        void Old(string p, int bytes) { File.WriteAllBytes(p, new byte[bytes]); File.SetLastWriteTimeUtc(p, DateTime.UtcNow.AddDays(-3)); }
        Old(Path.Combine(root, "a.tmp"), 1000);
        Old(Path.Combine(root, "sub", "b.tmp"), 2000);
        File.WriteAllBytes(Path.Combine(root, "novo.tmp"), new byte[500]);                   // recente: fica
        Old(Path.Combine(root, "somente-leitura.tmp"), 300); File.SetAttributes(Path.Combine(root, "somente-leitura.tmp"), FileAttributes.ReadOnly);
        Old(Path.Combine(root, "em-uso.tmp"), 400);
        Old(Path.Combine(outside, "importante.txt"), 5000);                                     // fora da pasta
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.Combine(root, "atalho")}\" \"{outside}\"") { CreateNoWindow = true, UseShellExecute = false })!.WaitForExit();
        T.Assert(Directory.Exists(Path.Combine(root, "atalho", "")) && File.Exists(Path.Combine(root, "atalho", "importante.txt")), "junção criada");

        var cat = new CleanCategory { Key = "t", Roots = new[] { root, root + "\\" }, MinAge = TimeSpan.FromDays(1) };
        long measured = DiskCleaner.Measure(cat, DateTime.UtcNow);
        T.Assert(measured == 1000 + 2000 + 300 + 400, $"medido {measured}");
        CleanResult r;
        using (File.Open(Path.Combine(root, "em-uso.tmp"), FileMode.Open, FileAccess.Read, FileShare.None))
            r = DiskCleaner.Clean(cat, DateTime.UtcNow);
        T.Assert(r.Files == 3 && r.Freed == 3300 && r.Skipped == 1, r.ToString());
        T.Assert(File.Exists(Path.Combine(outside, "importante.txt")), "NÃO pode apagar o que está fora, via junção");
        T.Assert(Directory.Exists(Path.Combine(root, "atalho")), "a junção em si fica");
        T.Assert(File.Exists(Path.Combine(root, "novo.tmp")) && File.Exists(Path.Combine(root, "em-uso.tmp")) && Directory.Exists(root));
        T.Assert(!Directory.Exists(Path.Combine(root, "sub")), "subpastas vazias saem");
        // raiz suspeita não é tocada
        var bad = new CleanCategory { Roots = new[] { @"C:\" }, MinAge = TimeSpan.Zero };
        T.Assert(DiskCleaner.Measure(bad, DateTime.UtcNow) == 0);
        Directory.Delete(Path.Combine(root, "atalho")); Directory.Delete(box, true);
    }
}
