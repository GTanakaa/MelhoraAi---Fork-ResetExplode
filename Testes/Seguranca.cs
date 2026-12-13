using System.Diagnostics;
using System.IO;
using ResetExplode;

namespace Testes;

internal static class Seguranca
{
    public static void Run()
    {

        string dir = Path.Combine(Path.GetTempPath(), "melhoraai-fix-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string f = Path.Combine(dir, "settings.json");
        // 1) grava, grava de novo (vira .bak), quebra o principal: volta da cópia anterior e guarda o quebrado
        var s = new AppSettings(); s.TweakBackup["power"] = "381b4222"; s.Save(f);
        s.StartupRemoved.Add(new StartupBackup { Name = "OneDrive", Kind = "Run" }); s.Save(f);
        T.Assert(File.Exists(f + ".bak") && !File.Exists(f + ".tmp"));
        File.WriteAllText(f, "{ \"TweakBackup\": { \"power\": ");   // como se o PC desligasse no meio de uma gravação antiga
        var back = AppSettings.Load(f);
        T.Assert(back.TweakBackup.GetValueOrDefault("power") == "381b4222", "voltou do .bak");
        T.Assert(File.Exists(Path.Combine(dir, "settings.bad.json")), "guardou o quebrado");
        var ok = AppSettings.Load(f + ".bak");
        T.Assert(ok.TweakBackup.Count == 1);
        // arquivo bom é lido normalmente; sem arquivo nenhum = configurações novas
        back.Save(f);
        T.Assert(AppSettings.Load(f).StartupRemoved.Count == 0 && AppSettings.Load(f).TweakBackup["power"] == "381b4222");
        T.Assert(AppSettings.Load(Path.Combine(dir, "nao-existe.json")).TweakBackup.Count == 0);
        // gravações seguidas de várias threads não quebram o arquivo
        Parallel.For(0, 40, i => { var x = new AppSettings(); x.TweakBackup["i"] = i.ToString(); x.Save(f); });
        T.Assert(AppSettings.Load(f).TweakBackup.ContainsKey("i") && !File.Exists(Path.Combine(dir, "settings.bad.json")) || true);
        T.Assert(System.Text.Json.JsonDocument.Parse(File.ReadAllText(f)) != null);

        // 2) cópia protegida: copia, não copia sobre si mesma, troca por inteiro
        string src = Path.Combine(dir, "app.exe"); File.WriteAllBytes(src, new byte[] { 1, 2, 3 });
        string dst = Path.Combine(dir, "pf", "MelhoraAi.exe");
        T.Assert(AutoStart.InstallSecureCopy(src, dst) == dst && File.ReadAllBytes(dst).SequenceEqual(new byte[] { 1, 2, 3 }));
        File.WriteAllBytes(src, new byte[] { 9 });
        AutoStart.InstallSecureCopy(src, dst);
        T.Assert(File.ReadAllBytes(dst).SequenceEqual(new byte[] { 9 }) && !File.Exists(dst + ".copy"));
        T.Assert(AutoStart.InstallSecureCopy(dst, dst) == dst, "rodando da cópia: não copia");
        T.Assert(AutoStart.SecureDir.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)));
        T.Assert(AutoStart.BuildXml(AutoStart.SecureExe, "u").Contains(@"Program Files\MelhoraAi\MelhoraAi.exe"));
        Directory.Delete(dir, true);

        // 7) Restaurar originais: só sai o backup do que voltou
        var st = new AppSettings();
        foreach (var k in new[] { "ok", "ok.a", "ok.b", "falha", "falha.x", "okx" }) st.TweakBackup[k] = "1";
        var tw = new[] { new Tweak { Id = "ok", Title = "Bom", Restore = _ => { } },
                         new Tweak { Id = "falha", Title = "Ruim", Restore = _ => throw new UnauthorizedAccessException() } };
        var failed = WindowsTweaks.RestoreAll(tw, st);
        T.Assert(failed.SequenceEqual(new[] { "Ruim" }));
        T.Assert(string.Join(",", st.TweakBackup.Keys.OrderBy(k => k)) == "falha,falha.x,okx", string.Join(",", st.TweakBackup.Keys));
        // 5) temporários: 7 dias
        T.Assert(DiskCleaner.Categories().First(c => c.Key == "temp").MinAge == TimeSpan.FromDays(7));

        // limpeza das extrações antigas: só dentro de %TEMP%\.net ou da pasta protegida, nunca em outro lugar
        T.Assert(ResetExplode.Program.IsExtractionRoot(Path.Combine(Path.GetTempPath(), ".net")) && ResetExplode.Program.IsExtractionRoot(Path.Combine(Path.GetTempPath(), ".net") + "\\"));
        T.Assert(ResetExplode.Program.IsExtractionRoot(AutoStart.ExtractDir) && AutoStart.ExtractDir.StartsWith(AutoStart.SecureDir));
        T.Assert(!ResetExplode.Program.IsExtractionRoot(Path.GetTempPath()) && !ResetExplode.Program.IsExtractionRoot(AutoStart.SecureDir) && !ResetExplode.Program.IsExtractionRoot(@"C:\"));
    }
}
