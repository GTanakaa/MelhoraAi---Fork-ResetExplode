using System.Diagnostics;
using System.Windows;

namespace ResetExplode;

/// <summary>Aba MELHORA FERRAMENTAS · Instalar apps: essenciais pós-formatação pelo winget.</summary>
public partial class MainWindow
{
    private List<InstallableApp>? _installApps;
    private bool _appsBusy, _appsStop;
    private List<PreinstalledRow>? _preRows;
    private bool _preBusy;

    private void InitApps()
    {
        if (_appsBusy) return;
        if (_installApps == null)
        {
            _installApps = AppInstaller.Catalog();
            AppsList.ItemsSource = _installApps;
            AppInstaller.RefreshInstalled(_installApps);
            foreach (var a in _installApps) a.Selected = a.PreSelect && !a.Installed;
        }
        else AppInstaller.RefreshInstalled(_installApps);

        if (_preRows == null) _ = RefreshPreinstalledAsync();

        bool winget = AppInstaller.WingetAvailable;
        BtnAppsStore.Visibility = winget ? Visibility.Collapsed : Visibility.Visible;
        BtnAppsInstall.IsEnabled = winget;
        int installed = _installApps.Count(a => a.Installed);
        AppsStatus.Text = winget
            ? $"{installed} de {_installApps.Count} já instalados. Marque o que quer e clique em INSTALAR SELECIONADOS."
            : "O winget não foi encontrado. Em PC recém-formatado ele aparece depois que a Microsoft Store atualiza o " +
              "\"Instalador de Aplicativo\": use o botão abaixo, espere atualizar e abra esta página de novo.";
    }

    private void BtnAppsAll_Click(object sender, RoutedEventArgs e)
    {
        if (_installApps == null || _appsBusy) return;
        foreach (var a in _installApps) a.Selected = !a.Installed;
    }

    private void BtnAppsNone_Click(object sender, RoutedEventArgs e)
    {
        if (_installApps == null || _appsBusy) return;
        foreach (var a in _installApps) a.Selected = false;
    }

    private void BtnAppsStore_Click(object sender, RoutedEventArgs e)
    {
        // Página do "Instalador de Aplicativo" (App Installer), que traz o winget.
        try { Process.Start(new ProcessStartInfo("ms-windows-store://pdp/?productid=9NBLGGH4NNS1") { UseShellExecute = true }); }
        catch (Exception ex) { AppsStatus.Text = $"Não foi possível abrir a Microsoft Store: {ex.Message}"; }
    }

    private async void BtnAppsInstall_Click(object sender, RoutedEventArgs e)
    {
        if (_installApps == null) return;
        if (_appsBusy) { _appsStop = true; BtnAppsInstall.IsEnabled = false; AppsStatus.Text = "Parando depois do app atual…"; return; }

        var sel = _installApps.Where(a => a.Selected && !a.Installed).ToList();
        if (sel.Count == 0) { AppsStatus.Text = "Nenhum app selecionado."; return; }
        if (sel.Any(a => a.WingetId == "RARLab.WinRAR") && sel.Any(a => a.WingetId == "7zip.7zip"))
        {
            var r = MessageBox.Show("WinRAR e 7-Zip fazem a mesma coisa. Instalar os dois mesmo assim?", "Instalar apps",
                                    MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
        }

        _appsBusy = true; _appsStop = false;
        BtnAppsInstall.Content = "PARAR";
        foreach (var a in sel) a.Status = "Na fila.";
        int ok = 0, done = 0;
        var failed = new List<string>();
        AppsProgress.ScaleX = 0;

        foreach (var app in sel)
        {
            if (_appsStop) { app.Status = "Não instalado (parado)."; continue; }
            AppsStatus.Text = $"Instalando {app.Name} ({done + 1} de {sel.Count})… baixando do site oficial, pode levar alguns minutos.";
            app.Status = "Instalando…";
            try
            {
                var (success, msg) = await AppInstaller.InstallAsync(app, CancellationToken.None);
                app.Status = msg;
                if (success) { ok++; app.Selected = false; }
                else failed.Add(app.Name);
            }
            catch (Exception ex) { app.Status = $"Falhou: {ex.Message}"; failed.Add(app.Name); }
            done++;
            AppsProgress.ScaleX = (double)done / sel.Count;
        }

        AppInstaller.RefreshInstalled(_installApps);
        _appsBusy = false;
        BtnAppsInstall.Content = "INSTALAR SELECIONADOS";
        BtnAppsInstall.IsEnabled = true;
        AppsStatus.Text = $"{ok} de {sel.Count} instalados." +
                          (failed.Count > 0 ? $" Falharam: {string.Join(", ", failed)} (veja o motivo na lista)." : "") +
                          (_appsStop ? " Instalação interrompida." : "");
    }

    // ================= Apps pré-instalados =================

    private async Task RefreshPreinstalledAsync()
    {
        if (_preBusy) return;
        _preBusy = true;
        BtnPreRemove.IsEnabled = false;
        PreStatus.Text = "Procurando apps pré-instalados…";
        try
        {
            var rows = await PreinstalledApps.ReadAsync();
            // Os removidos por aqui ficam na lista com REINSTALAR até voltarem.
            _settings.RemovedApps.RemoveAll(p => rows.Any(r => r.Info.Package.Equals(p, StringComparison.OrdinalIgnoreCase)));
            foreach (var p in _settings.RemovedApps)
                if (PreinstalledApps.Match(p) is { } info) rows.Add(new PreinstalledRow { Info = info, Removed = true, Status = "Removido por aqui." });
            _settings.Save();
            _preRows = rows;
            PreList.ItemsSource = rows;
            int n = rows.Count(r => !r.Removed);
            PreStatus.Text = n == 0 ? "Nenhum app desta lista está instalado."
                                    : $"{n} apps da lista estão instalados. Marque os que você não usa e clique em REMOVER SELECIONADOS.";
        }
        catch (Exception ex) { PreStatus.Text = $"Não foi possível listar os apps: {ex.Message}"; }
        finally { _preBusy = false; BtnPreRemove.IsEnabled = true; }
    }

    private async void BtnPreRemove_Click(object sender, RoutedEventArgs e)
    {
        if (_preRows == null || _preBusy) return;
        var sel = _preRows.Where(r => r.Selected && !r.Removed).ToList();
        if (sel.Count == 0) { PreStatus.Text = "Nenhum app marcado."; return; }
        if (MessageBox.Show(this, $"Remover {sel.Count} app(s)?\n\n" + string.Join("\n", sel.Select(r => "• " + r.Name)) +
                                  "\n\nSaem só da sua conta do Windows. Para ter de volta, o botão REINSTALAR desta lista abre o app na " +
                                  "Microsoft Store (os que a Microsoft já descontinuou podem não estar mais lá).",
                            "Apps pré-instalados", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        if (!await RestoreGuardAsync()) return;

        _preBusy = true;
        BtnPreRemove.IsEnabled = false;
        int ok = 0;
        foreach (var r in sel)
        {
            PreStatus.Text = $"Removendo {r.Name}…";
            r.Status = "Removendo…";
            string? err;
            try { err = await PreinstalledApps.RemoveAsync(r); }
            catch (Exception ex) { err = ex.Message; }
            if (err == null)
            {
                ok++;
                r.Selected = false;
                r.Removed = true;
                r.Status = "Removido.";
                if (!_settings.RemovedApps.Contains(r.Info.Package, StringComparer.OrdinalIgnoreCase)) _settings.RemovedApps.Add(r.Info.Package);
                LogChange($"app pré-instalado removido: {r.Name}");
            }
            else r.Status = $"Não removido: {err}";
        }
        _settings.Save();
        _preBusy = false;
        BtnPreRemove.IsEnabled = true;
        PreStatus.Text = $"{ok} de {sel.Count} removidos." + (ok < sel.Count ? " Veja o motivo na lista." : "");
    }

    private void PreReinstall_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: PreinstalledRow r }) return;
        try { Process.Start(new ProcessStartInfo(PreinstalledApps.StoreSearch(r.Info)) { UseShellExecute = true }); }
        catch (Exception ex) { PreStatus.Text = $"Não foi possível abrir a Microsoft Store: {ex.Message}"; }
    }
}
