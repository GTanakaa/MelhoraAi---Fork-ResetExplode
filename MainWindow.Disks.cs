using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ResetExplode;

/// <summary>Saúde dos discos, benchmark de disco (MELHORA BENCH) e exportação de relatório.</summary>
public partial class MainWindow
{
    // ================= Saúde dos discos =================

    private bool _diskHealthBusy;

    private async void RefreshDiskHealth()
    {
        if (_diskHealthBusy) return;
        _diskHealthBusy = true;
        BtnDiskRefresh.IsEnabled = false;
        DiskHealthStatus.Text = "Lendo os discos…";
        try
        {
            var sensors = _monitor.Rows.ToList();
            var cards = await Task.Run(() => DiskHealth.Read(sensors));
            DiskCards.ItemsSource = cards;
            int bad = cards.Count(c => c.Verdict is DiskVerdict.Warning or DiskVerdict.Critical);
            DiskHealthStatus.Text = cards.Count == 0
                ? "Nenhum disco encontrado."
                : bad == 0
                    ? $"{cards.Count} disco(s) · nenhum problema encontrado · lido às {DateTime.Now:HH:mm:ss}"
                    : $"{cards.Count} disco(s) · {bad} precisa(m) de atenção · lido às {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex) { DiskHealthStatus.Text = "Falhou: " + ex.Message; }
        finally
        {
            _diskHealthBusy = false;
            BtnDiskRefresh.IsEnabled = true;
        }
        await RefreshDiskOptAsync();
    }

    // ---------------- otimização (TRIM) ----------------

    private bool _diskOptBusy;
    private List<OptVolume> _optVols = new();

    private async Task RefreshDiskOptAsync()
    {
        if (_diskOptBusy) return;
        try
        {
            var (vols, trim, task) = await Task.Run(DiskOptimize.Read);
            _optVols = vols;
            var list = DiskOptimize.Findings(vols, trim, task, DateTime.Now);
            DiskOptList.ItemsSource = list;
            int warn = list.Count(x => x.Ok == false);
            DiskOptSummary.Text = "OTIMIZAÇÃO DOS DISCOS (TRIM)" + (warn > 0 ? $" · {warn} PONTO(S) DE ATENÇÃO" : " · EM DIA");
        }
        catch (Exception ex) { DiskOptStatus.Text = "Não foi possível ler: " + ex.Message; }
    }

    private async void DiskOpt_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: CheckFinding { Fix: string fix } } btn || _diskOptBusy) return;
        string? done = null;
        _diskOptBusy = true;
        btn.IsEnabled = false;
        try
        {
            if (fix == "trim")
            {
                if (MessageBox.Show("Ligar o TRIM do Windows (o padrão do sistema)?\n\nÉ seguro em qualquer SSD e não faz nada em HD.",
                                    "TRIM", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                DiskOptStatus.Text = "Ligando o TRIM…";
                await Task.Run(DiskOptimize.EnableTrim);
                LogChange("TRIM ligado");
                done = "TRIM ligado.";
            }
            else if (fix == "task")
            {
                await Task.Run(DiskOptimize.EnableTask);
                LogChange("otimização semanal dos discos ligada");
                done = "Otimização semanal do Windows ligada.";
            }
            else if (fix.StartsWith("opt:") && _optVols.FirstOrDefault(v => v.Letter == fix[4..]) is { Media: "SSD" or "HDD" } v)
            {
                bool ssd = v.Media == "SSD";
                if (!ssd && MessageBox.Show($"Desfragmentar o HD {v.Letter}:?\n\nPode levar de minutos a mais de uma hora. Dá para usar o PC, mas ele fica mais lento até terminar.",
                                            "Otimizar HD", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                DiskOptStatus.Text = ssd ? $"Fazendo o TRIM em {v.Letter}: (alguns segundos)…" : $"Desfragmentando {v.Letter}:… pode demorar.";
                await Task.Run(() => DiskOptimize.Optimize(v.Letter, ssd));
                LogChange(ssd ? $"TRIM feito em {v.Letter}:" : $"HD {v.Letter}: desfragmentado");
                done = ssd ? $"Pronto: TRIM feito em {v.Letter}:." : $"Pronto: {v.Letter}: desfragmentado.";
            }
        }
        catch (Exception ex) { DiskOptStatus.Text = "Não foi possível: " + ex.Message; }
        finally { _diskOptBusy = false; btn.IsEnabled = true; }
        if (done != null) { await RefreshDiskOptAsync(); DiskOptStatus.Text = done; }
    }

    private void BtnDiskRefresh_Click(object sender, RoutedEventArgs e) => RefreshDiskHealth();

    // ================= Benchmark de disco =================

    private void InitDiskBench()
    {
        if (_gameBenchRunning) return; // não mexe nos botões durante um teste
        string? keep = CheckedTag(DiskDrivePanel);
        DiskDrivePanel.Children.Clear();
        var drives = DiskBench.Drives();
        if (drives.Count == 0)
        {
            DiskStatus.Text = "Nenhuma unidade com espaço livre suficiente (1,5 GB).";
            BtnDiskBench.IsEnabled = false;
            return;
        }
        BtnDiskBench.IsEnabled = true;
        string pick = keep != null && drives.Any(d => d.Root == keep) ? keep
                    : drives.FirstOrDefault(d => d.Root.StartsWith("C", StringComparison.OrdinalIgnoreCase)).Root ?? drives[0].Root;
        foreach (var (root, text) in drives)
            DiskDrivePanel.Children.Add(new RadioButton
            {
                Content = text, Tag = root, GroupName = "DiskDrive",
                Style = (Style)FindResource("Chip"), IsChecked = root == pick,
            });
    }

    private async void BtnDiskBench_Click(object sender, RoutedEventArgs e)
    {
        if (_gameBenchRunning) { _gameBenchCts?.Cancel(); return; }
        if (AnyBenchRunning || TestRunning) { DiskStatus.Text = "Termine o outro teste antes."; return; }

        string root = CheckedTag(DiskDrivePanel) ?? "";
        if (root.Length == 0) { DiskStatus.Text = "Escolha uma unidade."; return; }
        long fileMb = long.Parse(CheckedTag(DiskSizePanel) ?? "1024");

        _gameBenchCts = new CancellationTokenSource();
        var ct = _gameBenchCts.Token;
        SetGameBenchRunning(BtnDiskBench, true);
        BtnDiskScan.IsEnabled = false;
        DiskDrivePanel.IsEnabled = DiskSizePanel.IsEnabled = false;
        DiskResult.ItemsSource = null;
        (string Phase, double Frac) progress = ("Preparando…", 0);
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Normal, (_, _) =>
        {
            DiskStatus.Text = progress.Phase;
            DiskProgress.ScaleX = progress.Frac;
        }, Dispatcher);
        timer.Start();

        try
        {
            // Os sensores consultam o driver do disco: pausa durante o teste para não atrapalhar a medição.
            _gpuBenchActive = true;
            var r = await Task.Run(() => DiskBench.Run(root, fileMb, (phase, f) => progress = (phase, f), ct), ct);
            ct.ThrowIfCancellationRequested();

            var rows = new List<MemRow>
            {
                new("Leitura sequencial", $"{r.SeqReadMBs:N0} MB/s", "Blocos de 1 MB. Mede copiar arquivos grandes e carregar jogos."),
                new("Escrita sequencial", $"{r.SeqWriteMBs:N0} MB/s", "Blocos de 1 MB, direto no disco. SSDs com cache SLC caem depois de gravar dezenas de GB."),
                new("Leitura 4 KB aleatória (1 por vez)", $"{r.ReadIopsQ1:N0} IOPS", $"Latência média de {r.ReadLatencyUs:0.0} µs. É o que define a sensação de rapidez do sistema e dos programas."),
                new("Escrita 4 KB aleatória (1 por vez)", $"{r.WriteIopsQ1:N0} IOPS", $"Latência média de {r.WriteLatencyUs:0.0} µs."),
                new("Leitura 4 KB aleatória (8 em paralelo)", $"{r.ReadIopsQ8:N0} IOPS", "Várias leituras ao mesmo tempo, como ao abrir muitos programas."),
            };
            DiskResult.ItemsSource = rows;
            DiskStatus.Text = $"Concluído em {r.Drive} · arquivo de teste ({r.FileMb} MB) apagado";
            SaveBenchRecord("disk", r.Score,
                $"{r.Drive} · {r.SeqReadMBs:N0}/{r.SeqWriteMBs:N0} MB/s · 4K {r.ReadIopsQ1 / 1000:0.#}k IOPS");
        }
        catch (OperationCanceledException) { DiskStatus.Text = "Cancelado (arquivo de teste apagado)"; }
        catch (Exception ex)
        {
            var inner = (ex as AggregateException)?.InnerException ?? ex;
            DiskStatus.Text = $"Falhou: {inner.Message}";
        }
        finally
        {
            _gpuBenchActive = false;
            timer.Stop();
            DiskProgress.ScaleX = 0;
            DiskDrivePanel.IsEnabled = DiskSizePanel.IsEnabled = true;
            BtnDiskScan.IsEnabled = true;
            SetGameBenchRunning(BtnDiskBench, false);
        }
    }

    // ================= Relatório exportável =================

    // Usado pelo botão da página Sistema e pelo do Checkup.
    private async void BtnReport_Click(object sender, RoutedEventArgs e)
    {
        var btn = (Button)sender;
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Exportar relatório",
            Filter = "Relatório HTML (*.html)|*.html|Dados JSON (*.json)|*.json",
            DefaultExt = ".html",
            FileName = $"MELHORA-AI-relatorio-{DateTime.Now:yyyyMMdd-HHmm}",
        };
        if (dlg.ShowDialog(this) != true) return;
        string path = dlg.FileName;
        bool json = string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase);

        btn.IsEnabled = false;
        btn.Content = "GERANDO…";
        try
        {
            // Dados que vivem na interface são copiados aqui (thread da tela); a leitura dos discos roda em segundo plano.
            var sensorsSnapshot = _monitor.Rows.ToList();
            var data = new ReportData
            {
                Date = DateTime.Now,
                AppVersion = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "",
                LogoBase64 = LoadLogoBase64(),
                System = (InfoCategories.ItemsSource as IEnumerable<InfoNode> ?? Enumerable.Empty<InfoNode>())
                         .Select(ReportBuilder.ToNode).Where(n => n != null).Cast<ReportNode>().ToList(),
                Gpus = _gpus.Select(g => new ReportGpu(g.Name, g.Subtitle,
                         g.Sections.Select(ReportBuilder.ToNode).Where(n => n != null).Cast<ReportNode>().ToList())).ToList(),
                Sensors = sensorsSnapshot.Select(s => new ReportSensor(s.Hardware, s.Category, s.Name, s.Value, s.Min, s.Max)).ToList(),
                Benchmarks = BuildBenchList(),
            };
            var disks = await Task.Run(() => DiskHealth.Read(sensorsSnapshot));
            data.Disks.AddRange(disks.Select(ReportBuilder.ToDisk));
            var power = await Task.Run(() => BatteryInfo.Read(sensorsSnapshot));
            data.Power.AddRange(power.Select(ReportBuilder.ToDisk));
            if (_lastNet != null)
                data.Network.AddRange(_lastNet.Select(ReportBuilder.ToDisk));

            data.Checkup.AddRange(await Task.Run(PerfCheckup.Run));

            string text = ReportBuilder.Scrub(json ? ReportBuilder.Json(data) : ReportBuilder.Html(data), ReportBuilder.Secrets());
            await File.WriteAllTextAsync(path, text, new UTF8Encoding(true));

            SystemSub.Text = $"Relatório salvo em {path}";
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Não foi possível gerar o relatório:\n" + ex.Message, "MELHORA AÍ", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            btn.Content = "EXPORTAR RELATÓRIO";
            btn.IsEnabled = true;
        }
    }

    private List<ReportBench> BuildBenchList()
    {
        string TestName(string t) => t switch
        {
            "gpu" => "Cena de jogo (GPU)", "sim" => "Simulação de jogo (CPU)", "mem" => "Memória e carregamento",
            "disk" => "Disco", "oc" => "MELHORA OC (estabilidade)", _ => t
        };
        var list = _settings.BenchRecords.Select(r => new ReportBench(r.Date, TestName(r.Test), r.Summary)).ToList();
        foreach (var r in _settings.BenchRuns)
        {
            var parts = new List<string>();
            if (r.Multi is double mt) parts.Add($"multi-core {mt:N0} pts");
            if (r.Single is double st) parts.Add($"single-core {st:N0} pts");
            if (r.Sustained) parts.Add("sustentado");
            list.Add(new ReportBench(r.Date, "Render (CPU)", string.Join(" · ", parts) + (string.IsNullOrEmpty(r.Cpu) ? "" : $" · {r.Cpu}")));
        }
        return list.OrderByDescending(b => b.Date).ToList();
    }

    private static string? LoadLogoBase64()
    {
        try
        {
            var info = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/logo-badge.png"));
            using var ms = new MemoryStream();
            info.Stream.CopyTo(ms);
            return Convert.ToBase64String(ms.ToArray());
        }
        catch { return null; }
    }
}
