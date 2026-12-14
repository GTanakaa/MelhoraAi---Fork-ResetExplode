using System.Diagnostics;
using System.Windows;

namespace ResetExplode;

/// <summary>Aba MELHORA FERRAMENTAS · Checkup, e o botão de solução usado também na aba Memória RAM.</summary>
public partial class MainWindow
{
    private async void RunCheckup()
    {
        BtnCheckupScan.IsEnabled = false;
        CheckupSummary.Text = "VERIFICANDO...";
        try
        {
            var list = await Task.Run(PerfCheckup.Run);
            CheckupList.ItemsSource = list;
            int warn = list.Count(x => x.Ok == false);
            CheckupSummary.Text = warn == 0 ? $"TUDO CERTO · {list.Count} ITENS" : $"{warn} PONTOS DE ATENÇÃO · {list.Count} ITENS";
        }
        catch (Exception ex) { CheckupSummary.Text = $"FALHA NA VERIFICAÇÃO · {ex.Message}"; }
        finally { BtnCheckupScan.IsEnabled = true; }
    }

    private void BtnCheckupScan_Click(object sender, RoutedEventArgs e) => RunCheckup();

    private async void Fix_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: CheckFinding { Fix: string fix } finding }) return;
        string arg = fix[(fix.IndexOf(':') + 1)..];
        try
        {
            switch (fix[..fix.IndexOf(':')])
            {
                case "tweak": await ApplyTweakFix(arg); break;
                case "nav": if (FindName(arg) is System.Windows.Controls.RadioButton nav) nav.IsChecked = true; break;
                case "hz": ShowHzMenu((FrameworkElement)sender, arg); break;
                case "uri": Process.Start(new ProcessStartInfo(arg) { UseShellExecute = true }); break;
                case "pagefile": await ApplyPageFileAuto(finding); break;
                case "x3dplan": await ApplyBalancedPlan(finding); break;
                case "bios":
                    MessageBox.Show(RamCheck.BiosGuide(arg, OcCheck.Motherboard().Maker), finding.Title, MessageBoxButton.OK, MessageBoxImage.Information);
                    break;
            }
        }
        catch (Exception ex) { MessageBox.Show($"Não foi possível: {ex.Message}", finding.Title, MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    // Lista as taxas que o monitor aceita na resolução atual; a pessoa escolhe.
    private void ShowHzMenu(FrameworkElement anchor, string device)
    {
        var d = PerfCheckup.DisplayInfo().FirstOrDefault(x => x.Device == device);
        if (d?.Rates is not { Length: > 0 } rates) { RunCheckup(); return; }
        var menu = new System.Windows.Controls.ContextMenu { PlacementTarget = anchor, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (int hz in rates)
        {
            var item = new System.Windows.Controls.MenuItem
            {
                Header = $"{hz} Hz" + (hz == d.Hz ? "  (atual)" : hz == d.MaxHz ? "  (máximo)" : ""),
                IsEnabled = hz != d.Hz,
            };
            item.Click += (_, _) => ApplyHz(d, hz);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void ApplyHz(DisplayInfo d, int hz)
    {
        string? err = PerfCheckup.SetRefresh(d.Device, hz);
        if (err != null) { MessageBox.Show($"Não foi possível usar {hz} Hz: {err}.", "Taxa de atualização", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        // Se a tela ficar preta a pessoa não consegue responder: sem resposta em 15 s, volta sozinho.
        int answer = MessageBoxTimeout(new System.Windows.Interop.WindowInteropHelper(this).Handle,
            $"O monitor agora está em {hz} Hz.\n\nManter? Se a tela ficou estranha ou preta, não faça nada: volta para {d.Hz} Hz em 15 segundos.",
            "Taxa de atualização", 0x4 | 0x20 | 0x40000, 0, 15000); // Sim/Não, pergunta, sempre na frente
        if (answer == 6) LogChange($"monitor {d.Hz} → {hz} Hz");
        else PerfCheckup.SetRefresh(d.Device, d.Hz);
        RunCheckup();
    }

    // MessageBox com tempo limite (user32; usado pelo próprio Windows). Sem resposta devolve 32000.
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, EntryPoint = "MessageBoxTimeoutW")]
    private static extern int MessageBoxTimeout(IntPtr hwnd, string text, string caption, uint type, ushort lang, int ms);

    private async Task ApplyBalancedPlan(CheckFinding finding)
    {
        if (MessageBox.Show("O plano de energia volta para o Equilibrado, o recomendado pela AMD para este Ryzen X3D. Vale na hora.\n\n" +
                            "Para trocar depois: Painel de Controle → Opções de Energia.",
                            finding.Title, MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        if (!await RestoreGuardAsync()) return;
        string? before = GameLauncher.ActiveScheme();
        GameLauncher.RestorePlan(X3dCheck.Balanced);
        if (string.Equals(GameLauncher.ActiveScheme(), X3dCheck.Balanced, StringComparison.OrdinalIgnoreCase)) LogChange("plano Equilibrado (Ryzen X3D)");
        else MessageBox.Show($"O Windows não aceitou a troca (plano atual: {before ?? "desconhecido"}).", finding.Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        RunCheckup();
    }

    private async Task ApplyPageFileAuto(CheckFinding finding)
    {
        if (MessageBox.Show("A memória virtual volta ao padrão do Windows: \"Gerenciar automaticamente o tamanho do arquivo de paginação\". " +
                            "O Windows escolhe o tamanho e aumenta sozinho quando precisa.\n\nVale depois de reiniciar o PC. " +
                            "Para desfazer: Win+R → SystemPropertiesPerformance → Avançado → Memória virtual → Alterar.",
                            finding.Title, MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        if (!await RestoreGuardAsync()) return;
        RamCheck.SetPageFileAuto();
        LogChange("memória virtual no automático");
        MessageBox.Show("Aplicado. Reinicie o PC para valer.", finding.Title, MessageBoxButton.OK, MessageBoxImage.Information);
        ScanRam();
    }

    // Mesmo ajuste e mesmo backup da aba Otimização: "Restaurar originais" lá desfaz o que foi ligado aqui.
    private async Task ApplyTweakFix(string id)
    {
        var t = _tweaks.FirstOrDefault(x => x.Id == id);
        if (t == null) return;
        var r = MessageBox.Show($"{t.Description}\n\n{t.Effect}\n\nDá para desfazer em MELHORA FERRAMENTAS · Otimização · Restaurar originais." +
                                (t.NeedsRestart ? "\n\nVale depois de reiniciar o PC." : ""),
                                $"Ativar: {t.Title}", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (r != MessageBoxResult.OK) return;
        if (!await RestoreGuardAsync()) return;
        t.Write(true, _settings);
        _settings.Save();
        t.Refresh();
        if (t.IsOn) LogChange($"{t.Title}: ligado");
        if (!t.IsOn) MessageBox.Show("O Windows não aceitou a mudança (pode exigir administrador).", t.Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        else if (t.NeedsRestart) MessageBox.Show("Aplicado. Reinicie o PC para valer.", t.Title, MessageBoxButton.OK, MessageBoxImage.Information);
        RunCheckup();
    }
}
