using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using NyshimuraDiag.App.Services;
using NyshimuraDiag.Core.Models;
using NyshimuraDiag.Core.Services;

namespace NyshimuraDiag.App.Views;

public partial class DriversPage : UserControl
{
    private readonly DriverService _driverService;
    private readonly WindowsUpdateAndStoreService _updateService;
    private readonly WorkbenchState _state;
    private List<DriverItem> _allDrivers = new();
    private List<WindowsUpdateItem> _pendingDrivers = new();

    public DriversPage()
    {
        InitializeComponent();
        _driverService = App.Services.GetRequiredService<DriverService>();
        _updateService = App.Services.GetRequiredService<WindowsUpdateAndStoreService>();
        _state = App.Services.GetRequiredService<WorkbenchState>();
        Loaded += async (_, _) => await LoadDriversAsync();
    }

    private async Task LoadDriversAsync()
    {
        DriverHeroTitle.Text = "Analisando os drivers do seu computador...";
        _allDrivers = await _driverService.ScanInstalledDriversAsync();
        var problemDrivers = _allDrivers.Where(d => d.HasProblem).ToList();
        int errors = problemDrivers.Count;
        _state.DriverErrorCount = errors;
        _state.ProblemDrivers = problemDrivers;

        if (errors == 0)
        {
            DriverHeroTitle.Text = "Tudo certo! Nenhum dispositivo com erro detectado";
            DriverSummaryText.Text = $"{_allDrivers.Count} drivers instalados e funcionando normalmente. Você pode clicar em 'Buscar Drivers Mais Atuais' para conferir se há versões mais novas.";
            DriverStatusCircle.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#16A34A"));
            DriverStatusIcon.Text = "✔";
        }
        else
        {
            DriverHeroTitle.Text = $"Atenção: {errors} dispositivo(s) com erro ou sem driver!";
            DriverSummaryText.Text = "Clique em 'Buscar Drivers Mais Atuais' para tentar baixar os drivers oficiais automaticamente.";
            DriverStatusCircle.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D97706"));
            DriverStatusIcon.Text = "!";
        }

        // Curated friendly view: only real physical hardware devices (filtering out virtual Windows Bluetooth/Debug services)
        var keyClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "DISPLAY", "NET", "MEDIA", "BLUETOOTH", "CAMERA", "IMAGE", "DISKDRIVE" };
        string[] noiseKeywords = { "Avrcp", "Enumerator", "Hands-Free", "RFCOMM", "A2dp", "Streaming Service", "Kernel Debug", "Personal Area", "WAN Miniport", "Hyper-V", "Virtual" };
        var keyList = _allDrivers
            .Where(d => d.HasProblem || (keyClasses.Contains(d.DeviceClass) && !noiseKeywords.Any(k => d.DeviceName.Contains(k, StringComparison.OrdinalIgnoreCase))))
            .DistinctBy(d => d.DeviceName)
            .OrderByDescending(d => d.HasProblem)
            .ThenBy(d => d.DeviceClass == "DISPLAY" ? 0 : d.DeviceClass == "NET" ? 1 : d.DeviceClass == "MEDIA" ? 2 : 3)
            .Take(15)
            .ToList();
        KeyDriversCards.ItemsSource = keyList;

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var q = FilterBox.Text?.Trim() ?? "";
        bool onlyErr = OnlyErrorsCheck.IsChecked == true;
        var filtered = _allDrivers.Where(d =>
            (!onlyErr || d.HasProblem) &&
            (string.IsNullOrEmpty(q) ||
             d.DeviceName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
             d.Manufacturer.Contains(q, StringComparison.OrdinalIgnoreCase) ||
             d.DeviceClass.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
        DriversGrid.ItemsSource = filtered;
    }

    private void FilterBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();
    private void FilterChanged(object sender, RoutedEventArgs e) => ApplyFilter();

    private async void SearchDriversBtn_Click(object sender, RoutedEventArgs e)
    {
        SearchDriversBtn.IsEnabled = false;
        SearchProgressBar.Visibility = Visibility.Visible;
        try
        {
            var progress = new Progress<string>(m => DriverLogText.Text = m);
            _pendingDrivers = await _driverService.SearchDriverUpdatesAsync(progress);
            PendingDriversGrid.ItemsSource = _pendingDrivers;
            PendingDriversPanel.Visibility = _pendingDrivers.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_pendingDrivers.Count == 0)
                DriverLogText.Text = "✔ Ótima notícia! Seus drivers já estão atualizados segundo o catálogo oficial da Microsoft.";
        }
        finally
        {
            SearchDriversBtn.IsEnabled = true;
            SearchProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private async void InstallDriversBtn_Click(object sender, RoutedEventArgs e)
    {
        InstallDriversBtn.IsEnabled = false;
        SearchProgressBar.Visibility = Visibility.Visible;
        try
        {
            var ids = _pendingDrivers.Where(d => d.IsSelected).Select(d => d.Id).ToList();
            var progress = new Progress<string>(m => DriverLogText.Text = m);
            var (_, msg) = await _updateService.InstallSelectedUpdatesAsync(ids, includeDrivers: true, progress);
            DriverLogText.Text = msg;
            await LoadDriversAsync();
        }
        finally
        {
            InstallDriversBtn.IsEnabled = true;
            SearchProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private async void BackupDriversBtn_Click(object sender, RoutedEventArgs e)
    {
        BackupDriversBtn.IsEnabled = false;
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                $"Backup_Drivers_{Environment.MachineName}_{DateTime.Now:yyyyMMdd_HHmm}");
            var progress = new Progress<string>(m => DriverLogText.Text = m);
            var (ok, _) = await _driverService.ExportDriverBackupAsync(folder, progress);
            DriverLogText.Text = ok
                ? $"✔ Cópia de segurança de todos os seus drivers salva em: {folder}"
                : $"Backup finalizado com avisos em: {folder}";
        }
        finally { BackupDriversBtn.IsEnabled = true; }
    }

    private async void RestorePointBtn_Click(object sender, RoutedEventArgs e)
    {
        RestorePointBtn.IsEnabled = false;
        try
        {
            var progress = new Progress<string>(m => DriverLogText.Text = m);
            var (ok, _) = await _driverService.CreateRestorePointAsync("NyshimuraDiag_Backup", progress);
            DriverLogText.Text = ok
                ? "✔ Ponto de Restauração criado com sucesso! Você pode voltar o Windows para este estado se precisar."
                : "Não foi possível criar o Ponto de Restauração (verifique se a Proteção do Sistema está ativada).";
        }
        finally { RestorePointBtn.IsEnabled = true; }
    }
}
