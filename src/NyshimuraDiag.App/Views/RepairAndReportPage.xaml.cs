using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;
using NyshimuraDiag.App.Services;
using NyshimuraDiag.Core.Models;
using NyshimuraDiag.Core.Services;

namespace NyshimuraDiag.App.Views;

public partial class RepairAndReportPage : UserControl
{
    private readonly DiagnosticsAndRecoveryService _diag;
    private readonly DiagnosticAdvisorService _advisor;
    private readonly ReportExportService _report;
    private readonly SystemInfoService _sysInfo;
    private readonly HardwareMonitorService _monitor;
    private readonly WorkbenchState _state;

    public RepairAndReportPage()
    {
        InitializeComponent();
        _diag = App.Services.GetRequiredService<DiagnosticsAndRecoveryService>();
        _advisor = App.Services.GetRequiredService<DiagnosticAdvisorService>();
        _report = App.Services.GetRequiredService<ReportExportService>();
        _sysInfo = App.Services.GetRequiredService<SystemInfoService>();
        _monitor = App.Services.GetRequiredService<HardwareMonitorService>();
        _state = App.Services.GetRequiredService<WorkbenchState>();

        Loaded += async (_, _) => await RefreshAdvisorAsync();
    }

    private async Task<BenchSnapshot> BuildCurrentSnapshotAsync(string stage)
    {
        var overview = _state.CurrentOverview ?? await _sysInfo.CollectOverviewAsync();
        _state.CurrentOverview = overview;
        var telemetry = _monitor.LatestSnapshot;

        var recs = _advisor.Analyze(overview, telemetry, _state.DriverErrorCount, _state.PendingUpdatesCount, _state.BsodCount, _state.StressResults);
        RecommendationsList.ItemsSource = recs;

        return new BenchSnapshot
        {
            Stage = stage,
            CapturedAt = DateTime.Now,
            TechnicianName = "Nyshimura Diag",
            CustomerName = string.IsNullOrWhiteSpace(CustomerNameBox.Text) ? Environment.UserName : CustomerNameBox.Text.Trim(),
            ServiceOrder = ServiceOrderBox.Text.Trim(),
            Notes = NotesBox.Text.Trim(),
            System = overview,
            CpuTempC = telemetry.CpuTempC,
            GpuTempC = telemetry.GpuTempC,
            MaxDiskTempC = telemetry.MaxStorageTempC,
            DriverErrorCount = _state.DriverErrorCount,
            PendingUpdatesCount = _state.PendingUpdatesCount,
            BsodCount = _state.BsodCount,
            StressResults = new List<StressTestResult>(_state.StressResults),
            Recommendations = recs
        };
    }

    private async Task RefreshAdvisorAsync() => await BuildCurrentSnapshotAsync("ANTES");

    private async void RunAdvisorBtn_Click(object sender, RoutedEventArgs e)
    {
        _state.CurrentOverview = await _sysInfo.CollectOverviewAsync();
        await RefreshAdvisorAsync();
        ReportStatusText.Text = $"✔ Recomendações atualizadas às {DateTime.Now:HH:mm:ss}.";
    }

    private static string GetReportsDirectory()
    {
        var exeDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
        var dir = Path.Combine(exeDir, "Laudos");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private async void ExportBeforeBtn_Click(object sender, RoutedEventArgs e)
    {
        ExportBeforeBtn.IsEnabled = false;
        try
        {
            _state.CurrentOverview = await _sysInfo.CollectOverviewAsync();
            var snap = await BuildCurrentSnapshotAsync("ANTES");
            _state.BeforeSnapshot = snap;

            var reportsDir = GetReportsDirectory();
            var stamp = DateTime.Now.ToString("yyyyMMdd_HHmm");
            var jsonPath = Path.Combine(reportsDir, $"Nyshimura_ANTES_{Environment.MachineName}_{stamp}.json");
            var htmlPath = Path.Combine(reportsDir, $"Laudo_ANTES_{Environment.MachineName}_{stamp}.html");

            _report.SaveSnapshot(snap, jsonPath);
            _report.ExportHtmlReport(snap, null, htmlPath);

            ReportStatusText.Text = $"✔ Laudo ANTES salvo em: {reportsDir}";
            Process.Start(new ProcessStartInfo(htmlPath) { UseShellExecute = true });
        }
        finally { ExportBeforeBtn.IsEnabled = true; }
    }

    private async void LoadAndCompareBtn_Click(object sender, RoutedEventArgs e)
    {
        var reportsDir = GetReportsDirectory();
        var before = _state.BeforeSnapshot;
        var dlg = new OpenFileDialog
        {
            Title = "Selecione o arquivo .JSON salvo ANTES de levar o PC à assistência",
            Filter = "Registro Nyshimura Diag (*.json)|*.json",
            InitialDirectory = reportsDir
        };
        if (dlg.ShowDialog() == true)
        {
            before = _report.LoadSnapshot(dlg.FileName);
            _state.BeforeSnapshot = before;
        }

        if (before == null)
        {
            ReportStatusText.Text = "Selecione um arquivo .json gerado anteriormente no botão '1. Gerar Laudo ANTES'.";
            return;
        }

        LoadAndCompareBtn.IsEnabled = false;
        try
        {
            _state.CurrentOverview = await _sysInfo.CollectOverviewAsync();
            var after = await BuildCurrentSnapshotAsync("DEPOIS");
            var diffs = _report.CompareHardwareIntegrity(before, after);
            int changed = diffs.Count(d => d.Changed);

            AuditDiffGrid.ItemsSource = diffs;
            AuditResultPanel.Visibility = Visibility.Visible;
            AuditResultPanel.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(changed == 0 ? "#22C55E" : "#EF4444"));
            AuditResultTitle.Text = changed == 0
                ? "✅ TUDO CONFERE! Nenhuma peça principal ou número de série foi alterado."
                : $"⚠️ ATENÇÃO: {changed} componente(s) diferente(s) do registro ANTES! Verifique na tabela abaixo.";

            var htmlPath = Path.Combine(reportsDir,
                $"Laudo_DEPOIS_Comparativo_{Environment.MachineName}_{DateTime.Now:yyyyMMdd_HHmm}.html");
            _report.ExportHtmlReport(after, before, htmlPath);

            ReportStatusText.Text = $"✔ Laudo Comparativo DEPOIS salvo em: {htmlPath}";
            Process.Start(new ProcessStartInfo(htmlPath) { UseShellExecute = true });
        }
        finally { LoadAndCompareBtn.IsEnabled = true; }
    }

    private void AppendRepairLog(string msg)
    {
        Dispatcher.Invoke(() =>
        {
            RepairConsoleText.Text += $"\n[{DateTime.Now:HH:mm:ss}] {msg}";
            RepairLogScroller.ScrollToEnd();
        });
    }

    private async void RunSfcBtn_Click(object sender, RoutedEventArgs e) => await _diag.RunRepairCommandAsync("SFC", new Progress<string>(AppendRepairLog), CancellationToken.None);
    private async void RunDismBtn_Click(object sender, RoutedEventArgs e) => await _diag.RunRepairCommandAsync("DISM", new Progress<string>(AppendRepairLog), CancellationToken.None);
    private async void RunNetResetBtn_Click(object sender, RoutedEventArgs e) => await _diag.RunRepairCommandAsync("NETRESET", new Progress<string>(AppendRepairLog), CancellationToken.None);
    private async void RunCleanupBtn_Click(object sender, RoutedEventArgs e) => await _diag.RunRepairCommandAsync("CLEANUP", new Progress<string>(AppendRepairLog), CancellationToken.None);

    private void OpenDevMgmt_Click(object sender, RoutedEventArgs e) => _diag.LaunchSystemTool("devmgmt.msc");
    private void OpenDiskMgmt_Click(object sender, RoutedEventArgs e) => _diag.LaunchSystemTool("diskmgmt.msc");
    private void OpenRegedit_Click(object sender, RoutedEventArgs e) => _diag.LaunchSystemTool("regedit.exe");
    private void OpenMsConfig_Click(object sender, RoutedEventArgs e) => _diag.LaunchSystemTool("msconfig.exe");
    private void OpenServices_Click(object sender, RoutedEventArgs e) => _diag.LaunchSystemTool("services.msc");
    private void OpenEventVwr_Click(object sender, RoutedEventArgs e) => _diag.LaunchSystemTool("eventvwr.msc");
    private void OpenMemoryDiag_Click(object sender, RoutedEventArgs e) => _diag.LaunchSystemTool("mdsched.exe");

    private async void ReadOemKeyBtn_Click(object sender, RoutedEventArgs e)
    {
        OemKeyTextBox.Text = "Consultando firmware UEFI...";
        OemKeyTextBox.Text = await _diag.GetWindowsOemProductKeyAsync();
    }

    private async void LoadWifiBtn_Click(object sender, RoutedEventArgs e)
    {
        LoadWifiBtn.IsEnabled = false;
        try { WifiGrid.ItemsSource = await _diag.GetSavedWifiProfilesAsync(); }
        finally { LoadWifiBtn.IsEnabled = true; }
    }

    private async void LoadUsersBtn_Click(object sender, RoutedEventArgs e)
    {
        UsersGrid.ItemsSource = await _diag.GetLocalUserAccountsAsync();
    }

    private async void ResetPasswordBtn_Click(object sender, RoutedEventArgs e)
    {
        if (UsersGrid.SelectedItem is not LocalUserAccountItem user)
        {
            AccountActionStatus.Text = "Selecione uma conta local na tabela acima primeiro.";
            return;
        }
        var (ok, output) = await _diag.ResetLocalAccountPasswordAsync(user.Name, NewPassBox.Text ?? "", null);
        AccountActionStatus.Text = ok ? $"✔ Senha da conta '{user.Name}' alterada com sucesso." : $"Erro: {output.Trim()}";
    }

    private async void EnableUserBtn_Click(object sender, RoutedEventArgs e)
    {
        if (UsersGrid.SelectedItem is not LocalUserAccountItem user) return;
        var (ok, output) = await _diag.ToggleLocalAccountAsync(user.Name, true, null);
        AccountActionStatus.Text = ok ? $"✔ Conta '{user.Name}' ativada." : $"Erro: {output.Trim()}";
        UsersGrid.ItemsSource = await _diag.GetLocalUserAccountsAsync();
    }

    private async void DisableUserBtn_Click(object sender, RoutedEventArgs e)
    {
        if (UsersGrid.SelectedItem is not LocalUserAccountItem user) return;
        var (ok, output) = await _diag.ToggleLocalAccountAsync(user.Name, false, null);
        AccountActionStatus.Text = ok ? $"✔ Conta '{user.Name}' desativada." : $"Erro: {output.Trim()}";
        UsersGrid.ItemsSource = await _diag.GetLocalUserAccountsAsync();
    }
}
