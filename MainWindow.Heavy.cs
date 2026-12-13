using System.IO;
using System.Windows;

namespace ResetExplode;

// "O que está pesando agora" (MELHORA OTIMIZA)
public partial class MainWindow
{
    private bool _measuringHeavy;

    private async Task MeasureHeavyAsync()
    {
        if (_measuringHeavy) return;
        _measuringHeavy = true;
        BtnHeavy.IsEnabled = false;
        HeavySummary.Text = "Medindo por 3 segundos…";
        try
        {
            var (apps, total) = await Task.Run(() =>
            {
                var r = HeavyApps.Measure(TimeSpan.FromSeconds(3));
                // liga ao item da inicialização pelo nome do .exe (só os que estão ligados)
                List<StartupEntry> startup;
                try { startup = StartupManager.List().Where(s => s.Enabled && !s.FileMissing).ToList(); } catch { startup = new(); }
                foreach (var h in r.Apps)
                    h.Startup = startup.FirstOrDefault(s => StartupManager.ExeFromCommand(s.Command) is string exe &&
                                                            Path.GetFileNameWithoutExtension(exe).Equals(h.Name, StringComparison.OrdinalIgnoreCase));
                return r;
            });
            HeavyList.ItemsSource = apps;
            HeavySummary.Text = HeavyApps.Summary(apps, total);
        }
        catch (Exception ex) { HeavySummary.Text = "Não foi possível medir: " + ex.Message; }
        finally { _measuringHeavy = false; BtnHeavy.IsEnabled = true; }
    }

    private async void BtnHeavy_Click(object sender, RoutedEventArgs e)
    {
        HeavyResult.Text = "";
        await MeasureHeavyAsync();
    }

    private async void HeavyClose_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: HeavyApp h }) return;
        var r = MessageBox.Show($"Fechar \"{h.Title}\"?\n\nSe tiver janela, recebe o pedido de fechar, como clicar no X: salve o que estiver aberto antes. " +
                                "Se rodar só em segundo plano, é encerrado.",
                                "MELHORA OTIMIZA", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        bool closed = await Task.Run(() => HeavyApps.Close(h.Name));
        HeavyResult.Text = closed ? $"{h.Title} fechado." : $"{h.Title} não fechou (pode estar pedindo para salvar algo, ou abrir de novo sozinho).";
        await MeasureHeavyAsync();
        RefreshApps();
        UpdateRamStatus();
    }

    private async void HeavyStartup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: HeavyApp { Startup: StartupEntry s } h }) return;
        if (s.Machine && !RequireAdmin()) return;
        try
        {
            // desliga como o Gerenciador de Tarefas: a entrada continua lá e pode ser religada na página Inicialização
            StartupManager.SetEnabled(s, false);
            LogChange($"{h.Title} não abre mais com o Windows");
            HeavyResult.Text = $"{h.Title} não abre mais com o Windows (vale na próxima vez que você ligar o PC). Para desfazer, use a página Inicialização.";
        }
        catch (Exception ex) { HeavyResult.Text = $"{h.Title}: não foi possível tirar da inicialização ({ex.Message})."; }
        await MeasureHeavyAsync();
    }
}
