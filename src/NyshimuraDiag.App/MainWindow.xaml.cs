using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;
using NyshimuraDiag.App.Services;
using NyshimuraDiag.App.Views;
using NyshimuraDiag.Core.Models;
using NyshimuraDiag.Core.Services;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace NyshimuraDiag.App;

public partial class MainWindow : FluentWindow
{
    private readonly HardwareMonitorService _monitorService;
    private readonly WorkbenchState _state;
    private readonly Dictionary<string, UserControl> _pages = new();
    private readonly DispatcherTimer _sidebarTimer;
    private long _lastPrintScreenMs;

    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYUP = 0x0105;
    private const int VK_SNAPSHOT = 0x2C;

    public MainWindow()
    {
        InitializeComponent();

        // Watch Windows OS theme changes automatically (Light <-> Dark in real time)
        SystemThemeWatcher.Watch(this, WindowBackdropType.Mica, true);
        UpdateThemeLabel();

        _monitorService = App.Services.GetRequiredService<HardwareMonitorService>();
        _state = App.Services.GetRequiredService<WorkbenchState>();
        _state.ActionLinkRequested += OnActionLinkRequested;

        SidebarMachineText.Text = $"{Environment.MachineName} ({Environment.UserName})";

        _sidebarTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _sidebarTimer.Tick += (_, _) =>
        {
            var snap = _monitorService.LatestSnapshot;
            var cpu = snap.CpuTempC.HasValue ? $"{snap.CpuTempC.Value:F0}°C" : "--";
            var gpu = snap.GpuTempC.HasValue ? $"{snap.GpuTempC.Value:F0}°C" : "--";
            SidebarLiveTempText.Text = $"CPU: {cpu}  |  GPU: {gpu}";
        };
        _sidebarTimer.Start();

        PreviewKeyUp += MainWindow_PreviewKeyUp;

        NavigateTo("Overview");
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (PresentationSource.FromVisual(this) is HwndSource source)
            source.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if ((msg == WM_KEYUP || msg == WM_SYSKEYUP) && wParam.ToInt32() == VK_SNAPSHOT)
        {
            HandlePrintScreenKey(altPressed: msg == WM_SYSKEYUP || Keyboard.Modifiers.HasFlag(ModifierKeys.Alt));
        }
        return IntPtr.Zero;
    }

    private void MainWindow_PreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Snapshot || e.SystemKey == Key.Snapshot)
        {
            HandlePrintScreenKey(altPressed: Keyboard.Modifiers.HasFlag(ModifierKeys.Alt));
        }
    }

    /// <summary>
    /// Because Nyshimura Diag runs elevated (requireAdministrator) for hardware sensors & repair,
    /// Windows UIPI prevents non-elevated Snipping Tool from receiving PrintScreen while our window is active.
    /// Handling VK_SNAPSHOT directly restores seamless PrintScreen / Snipping Tool behavior.
    /// </summary>
    private void HandlePrintScreenKey(bool altPressed)
    {
        var now = Environment.TickCount64;
        if (now - _lastPrintScreenMs < 500) return;
        _lastPrintScreenMs = now;

        if (altPressed)
        {
            CaptureWindowToClipboard();
            return;
        }

        if (IsSnippingToolOnPrintScreenEnabled())
        {
            try
            {
                Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true });
                return;
            }
            catch { }
        }

        CaptureFullScreenToClipboard();
    }

    private static bool IsSnippingToolOnPrintScreenEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Keyboard");
            var val = key?.GetValue("PrintScreenKeyForSnippingEnabled");
            if (val != null)
                return Convert.ToInt32(val) != 0;
        }
        catch { }

        // Windows 11 defaults PrintScreen to Snipping Tool
        return Environment.OSVersion.Version.Build >= 22000;
    }

    private void CaptureWindowToClipboard()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (GetWindowRect(hwnd, out var rect))
                CaptureRegionToClipboard(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
        }
        catch { }
    }

    private static void CaptureFullScreenToClipboard()
    {
        try
        {
            int x = GetSystemMetrics(SM_XVIRTUALSCREEN);
            int y = GetSystemMetrics(SM_YVIRTUALSCREEN);
            int w = GetSystemMetrics(SM_CXVIRTUALSCREEN);
            int h = GetSystemMetrics(SM_CYVIRTUALSCREEN);
            CaptureRegionToClipboard(x, y, w, h);
        }
        catch { }
    }

    private static void CaptureRegionToClipboard(int x, int y, int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        IntPtr hdcScreen = GetDC(IntPtr.Zero);
        IntPtr hdcMem = CreateCompatibleDC(hdcScreen);
        IntPtr hBitmap = CreateCompatibleBitmap(hdcScreen, width, height);
        IntPtr hOld = SelectObject(hdcMem, hBitmap);
        try
        {
            BitBlt(hdcMem, 0, 0, width, height, hdcScreen, x, y, SRCCOPY | CAPTUREBLT);
            var bmpSource = Imaging.CreateBitmapSourceFromHBitmap(
                hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            bmpSource.Freeze();
            Clipboard.SetImage(bmpSource);
        }
        finally
        {
            SelectObject(hdcMem, hOld);
            DeleteObject(hBitmap);
            DeleteDC(hdcMem);
            ReleaseDC(IntPtr.Zero, hdcScreen);
        }
    }

    private async void OnActionLinkRequested(AiActionLink action)
    {
        var normalized = NormalizeRoute(action.Route);
        var page = NavigateTo(normalized);

        if (page is BackupAndCloningPage backupPage)
        {
            await backupPage.ApplyAiPresetAsync(action);
        }
    }

    private static string NormalizeRoute(string route)
    {
        var r = (route ?? "").Trim().ToLowerInvariant();
        return r switch
        {
            "overview" or "visao" or "geral" or "home" => "Overview",
            "sensors" or "sensores" or "temperaturas" => "Sensors",
            "stress" or "estresse" => "Stress",
            "diagnostics" or "diagnostico" or "bancada" or "perifericos" => "Diagnostics",
            "drivers" => "Drivers",
            "updates" or "update" or "winget" or "loja" => "Updates",
            "backup" or "restore" or "restaurar" or "clonagem" or "vss" or "usb" => "Backup",
            "repair" or "reparo" or "laudo" => "Repair",
            "ai" or "ia" => "Ai",
            _ => "Overview"
        };
    }

    private UserControl NavigateTo(string key)
    {
        if (!_pages.TryGetValue(key, out var page))
        {
            page = key switch
            {
                "Overview" => new OverviewPage(),
                "Sensors" => new SensorsPage(),
                "Stress" => new StressTestPage(),
                "Diagnostics" => new DiagnosticsPage(),
                "Drivers" => new DriversPage(),
                "Updates" => new UpdatesAndStorePage(),
                "Backup" => new BackupAndCloningPage(),
                "Repair" => new RepairAndReportPage(),
                "Ai" => new AiAssistantPage(),
                _ => new OverviewPage()
            };
            _pages[key] = page;
        }

        PageHost.Content = page;

        // Highlight active nav button
        foreach (var child in NavMenuPanel.Children)
        {
            if (child is Wpf.Ui.Controls.Button btn && btn.Tag is string tag)
                btn.Appearance = tag == key ? ControlAppearance.Primary : ControlAppearance.Transparent;
        }

        return page;
    }

    private void NavButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Wpf.Ui.Controls.Button btn && btn.Tag is string key)
            NavigateTo(key);
    }

    private void BrandHeader_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var about = new AboutWindow { Owner = this };
        about.ShowDialog();
    }

    private void ThemeToggleButton_Click(object sender, RoutedEventArgs e)
    {
        var current = ApplicationThemeManager.GetAppTheme();
        var next = current == ApplicationTheme.Dark ? ApplicationTheme.Light : ApplicationTheme.Dark;
        ApplicationThemeManager.Apply(next, WindowBackdropType.Mica, true);
        UpdateThemeLabel();
    }

    private void UpdateThemeLabel()
    {
        var current = ApplicationThemeManager.GetAppTheme();
        ThemeStatusText.Text = current == ApplicationTheme.Dark ? "Tema: Escuro" : "Tema: Claro";
    }

    // Native Win32 helpers for PrintScreen capture fallback
    private const int SM_XVIRTUALSCREEN = 76;
    private const int SM_YVIRTUALSCREEN = 77;
    private const int SM_CXVIRTUALSCREEN = 78;
    private const int SM_CYVIRTUALSCREEN = 79;
    private const int SRCCOPY = 0x00CC0020;
    private const int CAPTUREBLT = 0x40000000;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int nIndex);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int nWidth, int nHeight);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr hObject);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight, IntPtr hdcSrc, int nXSrc, int nYSrc, int dwRop);
}
