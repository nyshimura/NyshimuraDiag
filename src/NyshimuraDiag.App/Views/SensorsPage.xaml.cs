using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using NyshimuraDiag.Core.Services;
using ScottPlot.Plottables;
using Wpf.Ui.Appearance;

namespace NyshimuraDiag.App.Views;

public partial class SensorsPage : UserControl
{
    private readonly HardwareMonitorService _monitor;
    private readonly DispatcherTimer _timer;
    private readonly DataStreamer _cpuStream;
    private readonly DataStreamer _gpuStream;
    private readonly DataStreamer _diskStream;
    private bool _paused;

    public SensorsPage()
    {
        InitializeComponent();
        _monitor = App.Services.GetRequiredService<HardwareMonitorService>();

        _cpuStream = TempPlot.Plot.Add.DataStreamer(90);
        _cpuStream.LegendText = "CPU (°C)";
        _cpuStream.LineColor = ScottPlot.Color.FromHex("#F97316");
        _cpuStream.LineWidth = 2.5f;

        _gpuStream = TempPlot.Plot.Add.DataStreamer(90);
        _gpuStream.LegendText = "GPU (°C)";
        _gpuStream.LineColor = ScottPlot.Color.FromHex("#22C55E");
        _gpuStream.LineWidth = 2.5f;

        _diskStream = TempPlot.Plot.Add.DataStreamer(90);
        _diskStream.LegendText = "Disco (°C)";
        _diskStream.LineColor = ScottPlot.Color.FromHex("#06B6D4");
        _diskStream.LineWidth = 2f;

        TempPlot.Plot.Axes.SetLimitsY(15, 105);
        TempPlot.Plot.YLabel("Temperatura (°C)");
        TempPlot.Plot.ShowLegend(ScottPlot.Alignment.UpperLeft);
        ApplyChartTheme();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += async (_, _) => await PollAndRenderAsync();
        Loaded += async (_, _) =>
        {
            ApplyChartTheme();
            await PollAndRenderAsync();
            _timer.Start();
        };
        Unloaded += (_, _) => _timer.Stop();
    }

    private void ApplyChartTheme()
    {
        bool isDark = ApplicationThemeManager.GetAppTheme() == ApplicationTheme.Dark;
        TempPlot.Plot.FigureBackground.Color = ScottPlot.Color.FromHex(isDark ? "#1E1E1E" : "#FFFFFF");
        TempPlot.Plot.DataBackground.Color = ScottPlot.Color.FromHex(isDark ? "#18181B" : "#F8FAFC");
        var fg = ScottPlot.Color.FromHex(isDark ? "#E2E8F0" : "#1E293B");
        TempPlot.Plot.Axes.Color(fg);
        TempPlot.Plot.Grid.MajorLineColor = ScottPlot.Color.FromHex(isDark ? "#27272A" : "#E2E8F0");
    }

    private async Task PollAndRenderAsync()
    {
        if (_paused) return;
        ApplyChartTheme();
        var snap = await Task.Run(() => _monitor.Poll());

        KpiCpuTemp.Text = snap.CpuTempC.HasValue ? $"{snap.CpuTempC.Value:F1} °C" : "-- °C";
        KpiCpuLoad.Text = $"Carga: {(snap.CpuLoadPercent?.ToString("F0") ?? "--")}% • Potência: {(snap.CpuPowerWatts?.ToString("F1") ?? "--")} W";

        KpiGpuTemp.Text = snap.GpuTempC.HasValue ? $"{snap.GpuTempC.Value:F1} °C" : "-- °C";
        KpiGpuMeta.Text = $"Hotspot: {(snap.GpuHotspotC?.ToString("F1") ?? "--")} °C • Carga: {(snap.GpuLoadPercent?.ToString("F0") ?? "--")}%";

        KpiRamLoad.Text = snap.RamLoadPercent.HasValue ? $"{snap.RamLoadPercent.Value:F0} %" : "-- %";
        KpiDiskTemp.Text = snap.MaxStorageTempC.HasValue ? $"{snap.MaxStorageTempC.Value:F0} °C" : "-- °C";

        if (snap.CpuTempC.HasValue) _cpuStream.Add(snap.CpuTempC.Value);
        if (snap.GpuTempC.HasValue) _gpuStream.Add(snap.GpuTempC.Value);
        if (snap.MaxStorageTempC.HasValue) _diskStream.Add(snap.MaxStorageTempC.Value);

        TempPlot.Refresh();
        SensorGroupsList.ItemsSource = snap.Groups;
    }

    private void PauseBtn_Click(object sender, RoutedEventArgs e)
    {
        _paused = !_paused;
        PauseBtnText.Text = _paused ? "Retomar Leitura" : "Pausar Leitura";
    }
}
