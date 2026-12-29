using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using NyshimuraDiag.App.Services;
using NyshimuraDiag.Core.Services;
using Wpf.Ui.Appearance;

namespace NyshimuraDiag.App;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show($"Erro inesperado no Nyshimura Diag:\n\n{args.Exception.Message}",
                "Nyshimura Diag", MessageBoxButton.OK, MessageBoxImage.Warning);
            args.Handled = true;
        };

        // Automatically sync with the PC's Windows Light or Dark theme
        ApplicationThemeManager.ApplySystemTheme();

        var services = new ServiceCollection();

        // Core services
        services.AddSingleton<HardwareBrandService>();
        services.AddSingleton<HardwareMonitorService>();
        services.AddSingleton<SystemInfoService>();
        services.AddSingleton<StressTestService>();
        services.AddSingleton<DriverService>();
        services.AddSingleton<WindowsUpdateAndStoreService>();
        services.AddSingleton<DiagnosticsAndRecoveryService>();
        services.AddSingleton<DiagnosticAdvisorService>();
        services.AddSingleton<BsodKnowledgeService>();
        services.AddSingleton<AiAssistantService>();
        services.AddSingleton<BackupAndCloningService>();
        services.AddSingleton<ReportExportService>();
        services.AddSingleton<WorkbenchState>();

        // Main window
        services.AddSingleton<MainWindow>();

        Services = services.BuildServiceProvider();

        // Start hardware sensor monitoring in background
        var monitor = Services.GetRequiredService<HardwareMonitorService>();
        Task.Run(() =>
        {
            monitor.Start();
            monitor.Poll();
        });

        var mainWindow = Services.GetRequiredService<MainWindow>();
        mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            Services?.GetService<HardwareMonitorService>()?.Dispose();
        }
        catch { }
        base.OnExit(e);
    }
}
