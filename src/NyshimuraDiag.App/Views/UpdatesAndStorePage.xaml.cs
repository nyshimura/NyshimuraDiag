using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using NyshimuraDiag.App.Services;
using NyshimuraDiag.Core.Models;
using NyshimuraDiag.Core.Services;

namespace NyshimuraDiag.App.Views;

public partial class UpdatesAndStorePage : UserControl
{
    private readonly WindowsUpdateAndStoreService _service;
    private readonly WorkbenchState _state;
    private List<WingetAppItem> _catalog;
    private List<WingetAppItem> _displayed;
    private List<WindowsUpdateItem> _winUpdates = new();

    public UpdatesAndStorePage()
    {
        InitializeComponent();
        _service = App.Services.GetRequiredService<WindowsUpdateAndStoreService>();
        _state = App.Services.GetRequiredService<WorkbenchState>();
        _catalog = _service.GetCuratedStoreCatalog();
        _displayed = new List<WingetAppItem>(_catalog);

        BuildCategoryButtons();
        StoreItemsList.ItemsSource = _displayed;
    }

    private void AppendLog(string line)
    {
        Dispatcher.Invoke(() =>
        {
            ConsoleLogText.Text += $"\n[{DateTime.Now:HH:mm:ss}] {line}";
            LogScroller.ScrollToEnd();
        });
    }

    private void BuildCategoryButtons()
    {
        var cats = new[] { "Todos" }.Concat(_catalog.Select(c => c.Category).Distinct()).ToList();
        foreach (var cat in cats)
        {
            var btn = new Wpf.Ui.Controls.Button
            {
                Content = cat,
                Margin = new Thickness(0, 0, 6, 6),
                Padding = new Thickness(10, 5, 10, 5),
                Appearance = cat == "Todos" ? Wpf.Ui.Controls.ControlAppearance.Primary : Wpf.Ui.Controls.ControlAppearance.Secondary
            };
            btn.Click += (_, _) =>
            {
                _displayed = cat == "Todos"
                    ? new List<WingetAppItem>(_catalog)
                    : _catalog.Where(x => x.Category == cat).ToList();
                StoreItemsList.ItemsSource = _displayed;
            };
            CategoryPanel.Children.Add(btn);
        }
    }

    private async void StoreSearchBtn_Click(object sender, RoutedEventArgs e)
    {
        var q = StoreSearchBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(q)) return;
        StoreSearchBtn.IsEnabled = false;
        AppendLog($"Buscando '{q}' no repositório oficial WinGet...");
        try
        {
            var found = await _service.SearchWingetCatalogAsync(q);
            _displayed = found;
            StoreItemsList.ItemsSource = _displayed;
            AppendLog($"Busca concluída: {found.Count} programa(s) encontrado(s).");
        }
        finally { StoreSearchBtn.IsEnabled = true; }
    }

    private void ResetCatalogBtn_Click(object sender, RoutedEventArgs e)
    {
        _displayed = new List<WingetAppItem>(_catalog);
        StoreItemsList.ItemsSource = _displayed;
    }

    private async void InstallMassBtn_Click(object sender, RoutedEventArgs e)
    {
        var selected = _catalog.Concat(_displayed).DistinctBy(x => x.Id).Where(x => x.IsSelected).ToList();
        if (selected.Count == 0)
        {
            AppendLog("Selecione pelo menos 1 software marcando a caixinha nos cards.");
            return;
        }
        InstallMassBtn.IsEnabled = false;
        try
        {
            var progress = new Progress<string>(AppendLog);
            await _service.InstallAppsInMassAsync(selected, progress, CancellationToken.None);
        }
        finally { InstallMassBtn.IsEnabled = true; }
    }

    private void ExportScriptBtn_Click(object sender, RoutedEventArgs e)
    {
        var selected = _catalog.Concat(_displayed).DistinctBy(x => x.Id).Where(x => x.IsSelected).ToList();
        if (selected.Count == 0)
        {
            AppendLog("Marque os softwares desejados na loja antes de exportar o script .BAT.");
            return;
        }
        var script = _service.GenerateMassInstallerScript(selected);
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            $"Nyshimura_Instalador_Massa_{DateTime.Now:yyyyMMdd_HHmm}.bat");
        File.WriteAllText(path, script);
        AppendLog($"✔ Script instalador em massa ({selected.Count} apps) salvo na Área de Trabalho: {path}");
    }

    private async void CheckUpgradesBtn_Click(object sender, RoutedEventArgs e)
    {
        CheckUpgradesBtn.IsEnabled = false;
        AppendLog("Verificando programas desatualizados via WinGet...");
        try
        {
            var list = await _service.CheckWingetUpgradesAsync();
            UpgradesGrid.ItemsSource = list;
            AppendLog($"Encontrados {list.Count} programa(s) com atualização disponível.");
        }
        finally { CheckUpgradesBtn.IsEnabled = true; }
    }

    private async void UpgradeAllBtn_Click(object sender, RoutedEventArgs e)
    {
        UpgradeAllBtn.IsEnabled = false;
        try
        {
            await _service.UpgradeAllAppsAsync(new Progress<string>(AppendLog), CancellationToken.None);
        }
        finally { UpgradeAllBtn.IsEnabled = true; }
    }

    private async void SearchWinUpdateBtn_Click(object sender, RoutedEventArgs e)
    {
        SearchWinUpdateBtn.IsEnabled = false;
        try
        {
            _winUpdates = await _service.SearchWindowsUpdatesAsync(new Progress<string>(AppendLog));
            _state.PendingUpdatesCount = _winUpdates.Count;
            WinUpdatesGrid.ItemsSource = _winUpdates;
        }
        finally { SearchWinUpdateBtn.IsEnabled = true; }
    }

    private async void InstallWinUpdateBtn_Click(object sender, RoutedEventArgs e)
    {
        var ids = _winUpdates.Where(u => u.IsSelected).Select(u => u.Id).ToList();
        if (ids.Count == 0)
        {
            AppendLog("Nenhuma atualização do Windows selecionada.");
            return;
        }
        InstallWinUpdateBtn.IsEnabled = false;
        try
        {
            await _service.InstallSelectedUpdatesAsync(ids, includeDrivers: false, new Progress<string>(AppendLog));
        }
        finally { InstallWinUpdateBtn.IsEnabled = true; }
    }
}
