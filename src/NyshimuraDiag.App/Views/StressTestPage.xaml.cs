using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using NyshimuraDiag.App.Services;
using NyshimuraDiag.Core.Models;
using NyshimuraDiag.Core.Services;

namespace NyshimuraDiag.App.Views;

public partial class StressTestPage : UserControl
{
    private readonly StressTestService _stressService;
    private readonly WorkbenchState _state;
    private CancellationTokenSource? _cts;

    public StressTestPage()
    {
        InitializeComponent();
        _stressService = App.Services.GetRequiredService<StressTestService>();
        _state = App.Services.GetRequiredService<WorkbenchState>();

        int maxThreads = Environment.ProcessorCount;
        CpuThreadsCombo.Items.Add(maxThreads);
        if (maxThreads >= 4) CpuThreadsCombo.Items.Add(maxThreads / 2);
        CpuThreadsCombo.Items.Add(2);
        CpuThreadsCombo.Items.Add(1);
        CpuThreadsCombo.SelectedIndex = 0;

        foreach (var d in DriveInfo.GetDrives().Where(x => x.IsReady && x.DriveType == DriveType.Fixed))
            DiskDriveCombo.Items.Add(d.Name);
        if (DiskDriveCombo.Items.Count > 0) DiskDriveCombo.SelectedIndex = 0;

        RefreshResults();
    }

    private void SetRunning(bool running, string title)
    {
        RunCpuBtn.IsEnabled = !running;
        RunRamBtn.IsEnabled = !running;
        RunGpuBtn.IsEnabled = !running;
        RunDiskBtn.IsEnabled = !running;
        StopAllBtn.IsEnabled = running;
        StatusTitleText.Text = title;
    }

    private void RefreshResults()
    {
        ResultsGrid.ItemsSource = null;
        ResultsGrid.ItemsSource = _state.StressResults.AsEnumerable().Reverse().ToList();
    }

    private float GetThermalCutoff() => (float)(ThermalCutoffBox.Value ?? 95);

    private async void RunCpuBtn_Click(object sender, RoutedEventArgs e)
    {
        int threads = Convert.ToInt32(CpuThreadsCombo.SelectedItem ?? Environment.ProcessorCount);
        int mins = int.Parse(((ComboBoxItem)CpuDurationCombo.SelectedItem).Content.ToString() ?? "1");

        _cts = new CancellationTokenSource();
        SetRunning(true, $"Executando CPU Stress ({threads} threads)...");
        var progress = new Progress<string>(msg => StatusDetailText.Text = msg);

        var result = await _stressService.RunCpuStressAsync(threads, TimeSpan.FromMinutes(mins), GetThermalCutoff(), progress, _cts.Token);
        _state.StressResults.Add(result);
        RefreshResults();
        SetRunning(false, result.Passed ? "CPU Stress concluído — APROVADO" : "CPU Stress interrompido / alerta");
        StatusDetailText.Text = result.Summary;
    }

    private async void RunRamBtn_Click(object sender, RoutedEventArgs e)
    {
        var pctStr = ((ComboBoxItem)RamPercentCombo.SelectedItem).Content.ToString()?.Replace("%", "") ?? "50";
        int pct = int.Parse(pctStr);
        int passes = int.Parse(((ComboBoxItem)RamPassesCombo.SelectedItem).Content.ToString() ?? "2");

        _cts = new CancellationTokenSource();
        SetRunning(true, $"Executando Teste de Memória RAM ({pct}% livre)...");
        var progress = new Progress<string>(msg => StatusDetailText.Text = msg);

        var result = await _stressService.RunRamStressAsync(pct, passes, progress, _cts.Token);
        _state.StressResults.Add(result);
        RefreshResults();
        SetRunning(false, result.Passed ? "Teste de RAM concluído — SEM ERROS" : "Teste de RAM — ATENÇÃO/ERRO");
        StatusDetailText.Text = result.Summary;
    }

    private void RunGpuBtn_Click(object sender, RoutedEventArgs e)
    {
        var started = DateTime.Now;
        var win = new GpuStressWindow(GetThermalCutoff());
        win.ShowDialog();

        var result = new StressTestResult
        {
            TestType = "GPU 3D Burn-In",
            StartedAt = started,
            FinishedAt = DateTime.Now,
            Passed = !win.StoppedByThermalSafety,
            StoppedByThermalSafety = win.StoppedByThermalSafety,
            PeakGpuTempC = win.PeakGpuTempC,
            Summary = win.StoppedByThermalSafety
                ? $"Interrompido por proteção térmica na GPU ({win.PeakGpuTempC:F1}°C)."
                : $"Teste 3D encerrado sem artefatos/travamentos. Pico GPU: {(win.PeakGpuTempC > 0 ? $"{win.PeakGpuTempC:F1}°C" : "N/D")}."
        };
        _state.StressResults.Add(result);
        RefreshResults();
        StatusTitleText.Text = "GPU 3D Burn-In finalizado";
        StatusDetailText.Text = result.Summary;
    }

    private async void RunDiskBtn_Click(object sender, RoutedEventArgs e)
    {
        var root = DiskDriveCombo.SelectedItem?.ToString() ?? "C:\\";
        var sizeStr = ((ComboBoxItem)DiskSizeCombo.SelectedItem).Content.ToString()?.Replace(" MB", "") ?? "256";
        int sizeMb = int.Parse(sizeStr);

        _cts = new CancellationTokenSource();
        SetRunning(true, $"Executando Benchmark de Disco ({root})...");
        var progress = new Progress<string>(msg => StatusDetailText.Text = msg);

        var result = await _stressService.RunDiskBenchmarkAsync(root, sizeMb, progress, _cts.Token);
        _state.StressResults.Add(result);
        RefreshResults();
        SetRunning(false, "Benchmark de Disco concluído");
        StatusDetailText.Text = result.Summary;
    }

    private void StopAllBtn_Click(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        StatusTitleText.Text = "Cancelando teste...";
    }
}
