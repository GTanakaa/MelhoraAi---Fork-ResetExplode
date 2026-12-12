using System.Windows;

namespace ResetExplode;

/// <summary>Limpeza de disco (MELHORA OTIMIZA): mede ao abrir a página, apaga só o que foi marcado, depois de confirmar.</summary>
public partial class MainWindow
{
    private List<CleanCategory>? _clean;
    private bool _cleanBusy;

    private async Task InitCleanAsync()
    {
        if (_clean != null) return;
        _clean = DiskCleaner.Categories();
        foreach (var c in _clean) c.PropertyChanged += (_, _) => UpdateCleanTotal();
        CleanItems.ItemsSource = _clean;
        await MeasureCleanAsync();
    }

    private async Task MeasureCleanAsync()
    {
        if (_clean == null || _cleanBusy) return;
        _cleanBusy = true;
        BtnClean.IsEnabled = BtnCleanScan.IsEnabled = false;
        CleanTotal.Text = "medindo…";
        try
        {
            var cats = _clean;
            var now = DateTime.UtcNow;
            var sizes = await Task.Run(() => cats.Select(c => { try { return DiskCleaner.Measure(c, now); } catch { return 0L; } }).ToList());
            for (int i = 0; i < cats.Count; i++) cats[i].Bytes = sizes[i];
            var big = cats.Where(c => c.Key is "shaders-nvidia" or "shaders-amd" && c.Bytes > 20L * 1024 * 1024 * 1024).ToList();
            CleanTip.Text = string.Join("\n", big.Select(c => c.Key == "shaders-nvidia"
                ? $"O cache de shaders da NVIDIA está com {DriveCard.Fmt(c.Bytes)}. Para não crescer tanto de novo: Painel de Controle NVIDIA → " +
                  "Gerenciar as configurações em 3D → Tamanho do cache do sombreador → 10 GB."
                : $"O cache de shaders da AMD está com {DriveCard.Fmt(c.Bytes)}. A AMD não deixa limitar o tamanho; " +
                  "limpe por aqui de vez em quando (ou em Adrenalin → Jogos → Gráficos → Avançado → Redefinir cache de shaders)."));
        }
        finally
        {
            _cleanBusy = false;
            BtnClean.IsEnabled = BtnCleanScan.IsEnabled = true;
            UpdateCleanTotal();
        }
    }

    private void UpdateCleanTotal()
    {
        if (_clean == null || _cleanBusy) return;
        long sel = _clean.Where(c => c.Selected && c.Bytes > 0).Sum(c => c.Bytes);
        CleanTotal.Text = sel > 0 ? $"{DriveCard.Fmt(sel)} marcados" : "nada marcado";
    }

    private async void BtnCleanScan_Click(object sender, RoutedEventArgs e) => await MeasureCleanAsync();

    private async void BtnClean_Click(object sender, RoutedEventArgs e)
    {
        if (_clean == null || _cleanBusy) return;
        var pick = _clean.Where(c => c.Selected && c.Bytes > 0).ToList();
        if (pick.Count == 0) { CleanResultText.Text = "Marque pelo menos um item com algo para limpar."; return; }

        string list = string.Join("\n", pick.Select(c => $"• {c.Title}: {DriveCard.Fmt(c.Bytes)}"));
        bool recycle = pick.Any(c => c.RecycleBin);
        var ok = MessageBox.Show(this,
            $"Apagar agora?\n\n{list}\n\nArquivos em uso são pulados. Documentos, fotos e jogos não são tocados." +
            (recycle ? "\n\nAtenção: o que está na lixeira é apagado de vez e não dá para recuperar." : ""),
            "MELHORA OTIMIZA · Limpeza de disco", MessageBoxButton.YesNo, recycle ? MessageBoxImage.Warning : MessageBoxImage.Question, MessageBoxResult.No);
        if (ok != MessageBoxResult.Yes) return;

        _cleanBusy = true;
        BtnClean.IsEnabled = BtnCleanScan.IsEnabled = false;
        CleanTotal.Text = "limpando…";
        try
        {
            var now = DateTime.UtcNow;
            var results = await Task.Run(() => pick.Select(c => { try { return DiskCleaner.Clean(c, now); } catch { return new CleanResult(0, 0, 1); } }).ToList());
            long freed = results.Sum(r => r.Freed);
            var shaders = pick.Where((c, i) => c.Key.StartsWith("shaders") && results[i].Freed > 0).Select(c => c.Key switch { "shaders-dx" => "DirectX", "shaders-nvidia" => "NVIDIA", "shaders-amd" => "AMD", _ => "Intel" }).ToList();
            if (shaders.Count > 0) LogChange("cache de shaders limpo (" + string.Join(", ", shaders) + ")");
            int skipped = results.Sum(r => r.Skipped);
            CleanResultText.Text = $"Liberados {DriveCard.Fmt(freed)}." + (skipped > 0 ? $" {skipped:N0} arquivo(s) em uso ficaram (saem numa próxima limpeza)." : "");
            AddEvent("", "Limpeza de disco", $"Liberados {DriveCard.Fmt(freed)}", DriveCard.Fmt(freed));
        }
        finally { _cleanBusy = false; }
        await MeasureCleanAsync();
        RefreshDrives();
    }
}
