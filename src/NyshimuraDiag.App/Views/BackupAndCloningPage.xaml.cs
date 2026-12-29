using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;
using NyshimuraDiag.Core.Models;
using NyshimuraDiag.Core.Services;

namespace NyshimuraDiag.App.Views;

public partial class BackupAndCloningPage : UserControl
{
    private readonly BackupAndCloningService _service;
    private List<BackupTargetItem> _targets = new();
    private RestorePackageInfo? _currentRestorePackage;
    private bool _targetsLoaded;
    private bool _suppressQuickCombo;

    private sealed class QuickDestOption
    {
        public string Label { get; init; } = "";
        public string Path { get; init; } = "";
        public override string ToString() => Label;
    }

    public BackupAndCloningPage()
    {
        InitializeComponent();
        _service = App.Services.GetRequiredService<BackupAndCloningService>();
        Loaded += async (_, _) =>
        {
            if (BackupDestQuickCombo.Items.Count == 0)
                PopulateDrives();
            if (!_targetsLoaded)
                await ScanTargetsAsync();
            if (UsbDrivesCombo.Items.Count == 0)
                await RefreshUsbAsync();
            await RefreshExternalToolButtonsAsync();
        };
    }

    private void AppendLog(string msg)
    {
        Dispatcher.Invoke(() =>
        {
            BackupLogText.Text += $"\n[{DateTime.Now:HH:mm:ss}] {msg}";
            BackupLogScroller.ScrollToEnd();
        });
    }

    private void PopulateDrives()
    {
        _suppressQuickCombo = true;
        try
        {
            BackupDestQuickCombo.Items.Clear();
            VssTargetCombo.Items.Clear();

            var exeDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
            var desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

            BackupDestQuickCombo.Items.Add(new QuickDestOption { Label = "📁 Pasta do Programa", Path = exeDir });
            BackupDestQuickCombo.Items.Add(new QuickDestOption { Label = "🖥 Área de Trabalho (Desktop)", Path = desktopDir });

            foreach (var d in DriveInfo.GetDrives().Where(x => x.IsReady))
            {
                var freeGb = d.AvailableFreeSpace / 1073741824.0;
                BackupDestQuickCombo.Items.Add(new QuickDestOption { Label = $"💾 {d.Name} ({freeGb:F0} GB livres)", Path = d.Name });
                if (!d.Name.StartsWith("C:", StringComparison.OrdinalIgnoreCase))
                    VssTargetCombo.Items.Add(d.Name.TrimEnd('\\'));
            }

            if (BackupDestQuickCombo.Items.Count > 0 && string.IsNullOrWhiteSpace(BackupDestPathBox.Text))
            {
                BackupDestQuickCombo.SelectedIndex = 0;
                if (BackupDestQuickCombo.SelectedItem is QuickDestOption opt)
                    BackupDestPathBox.Text = opt.Path;
            }
            if (VssTargetCombo.Items.Count > 0) VssTargetCombo.SelectedIndex = 0;
        }
        finally
        {
            _suppressQuickCombo = false;
        }
    }

    private void BackupDestQuickCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressQuickCombo) return;
        if (BackupDestQuickCombo.SelectedItem is QuickDestOption opt)
            BackupDestPathBox.Text = opt.Path;
    }

    private void BrowseBackupDestBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Escolha a pasta de destino para salvar o Backup"
        };
        if (Directory.Exists(BackupDestPathBox.Text.Trim()))
            dlg.InitialDirectory = BackupDestPathBox.Text.Trim();

        if (dlg.ShowDialog() == true)
        {
            BackupDestPathBox.Text = dlg.FolderName;
            AppendLog($"Destino personalizado definido: {dlg.FolderName}");
        }
    }

    private async Task ScanTargetsAsync()
    {
        RescanBackupBtn.IsEnabled = false;
        AppendLog("Escaneando pastas de Perfil, Receita Federal (RFB) e AppData (Adobe, Antigravity, VS Code, Navegadores)...");
        try
        {
            _targets = await _service.DiscoverBackupTargetsAsync();
            _targetsLoaded = true;
            BackupTargetsGrid.ItemsSource = _targets;
            var totalGb = _targets.Where(t => t.IsSelected).Sum(t => t.SizeMb) / 1024.0;
            AppendLog($"Encontrados {_targets.Count} itens para backup (selecionados: ~{totalGb:F2} GB).");
        }
        finally { RescanBackupBtn.IsEnabled = true; }
    }

    private async void RescanBackupBtn_Click(object sender, RoutedEventArgs e)
    {
        PopulateDrives();
        await ScanTargetsAsync();
    }

    private async void StartBackupBtn_Click(object sender, RoutedEventArgs e)
    {
        var dest = ExpandCustomPath(BackupDestPathBox.Text.Trim());
        if (string.IsNullOrWhiteSpace(dest))
        {
            AppendLog("Selecione ou digite uma pasta de destino personalizada primeiro.");
            return;
        }

        try
        {
            Directory.CreateDirectory(dest);
        }
        catch (Exception ex)
        {
            AppendLog($"Caminho de destino inválido ({dest}): {ex.Message}");
            return;
        }

        StartBackupBtn.IsEnabled = false;
        try
        {
            var (_, folder) = await _service.RunSmartBackupAsync(
                _targets,
                dest,
                BackupCertsCheck.IsChecked == true,
                BackupWifiCheck.IsChecked == true,
                BackupDriversCheck.IsChecked == true,
                new Progress<string>(AppendLog),
                CancellationToken.None);

            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        }
        finally { StartBackupBtn.IsEnabled = true; }
    }

    // ================= TAB 2: RESTORE TO NEW PC =================

    private async void BrowseRestoreFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Selecione a pasta de backup (Backup_Nyshimura_...)"
        };
        if (dlg.ShowDialog() == true)
        {
            RestoreSourcePathBox.Text = dlg.FolderName;
            await InspectRestoreFolderAsync(dlg.FolderName);
        }
    }

    private async void ScanRestoreBtn_Click(object sender, RoutedEventArgs e)
    {
        var folder = ExpandCustomPath(RestoreSourcePathBox.Text.Trim());
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            AppendLog("Selecione uma pasta de backup válida para analisar.");
            return;
        }
        await InspectRestoreFolderAsync(folder);
    }

    private async Task InspectRestoreFolderAsync(string folder)
    {
        ScanRestoreBtn.IsEnabled = false;
        StartRestoreBtn.IsEnabled = false;
        AppendLog($"Analisando pasta de backup para restauração: {folder}...");
        try
        {
            var pkg = await _service.InspectBackupForRestoreAsync(folder);
            _currentRestorePackage = pkg;
            RestoreItemsGrid.ItemsSource = pkg.Items;

            RestoreCertsCheck.IsEnabled = pkg.CertificatesCount > 0;
            RestoreCertsCheck.IsChecked = pkg.CertificatesCount > 0;
            RestoreCertsCheck.Content = pkg.CertificatesCount > 0
                ? $"📜 Copiar {pkg.CertificatesCount} Certificado(s) Digital(is) para Área de Trabalho"
                : "📜 Certificados Digitais (nenhum encontrado neste backup)";

            RestoreWifiCheck.IsEnabled = pkg.WifiCount > 0;
            RestoreWifiCheck.IsChecked = pkg.WifiCount > 0;
            RestoreWifiCheck.Content = pkg.WifiCount > 0
                ? $"📡 Importar {pkg.WifiCount} Senha(s) de Wi-Fi no Windows"
                : "📡 Senhas de Wi-Fi (nenhuma encontrada neste backup)";

            RestoreDriversCheck.IsEnabled = pkg.DriversInfCount > 0;
            RestoreDriversCheck.IsChecked = false; // opt-in for new PC since hardware may differ
            RestoreDriversCheck.Content = pkg.DriversInfCount > 0
                ? $"🧩 Instalar Drivers do Backup ({pkg.DriversInfCount} .inf — marque apenas se for o mesmo PC)"
                : "🧩 Drivers (nenhum encontrado neste backup)";

            var dateStr = pkg.CreatedAt.HasValue ? pkg.CreatedAt.Value.ToString("dd/MM/yyyy HH:mm") : "data não registrada";
            RestoreOriginBanner.Visibility = Visibility.Visible;
            RestoreOriginInfoText.Text = pkg.HasManifest
                ? $"✔ Backup identificado: PC '{pkg.SourceMachineName}' (usuário '{pkg.SourceUserName}', {dateStr}) → será restaurado para o perfil atual '{Environment.UserName}'."
                : $"✔ Backup detectado por estrutura de pastas → os arquivos serão restaurados para o perfil atual '{Environment.UserName}'.";

            var hasAnything = pkg.Items.Count > 0 || pkg.CertificatesCount > 0 || pkg.WifiCount > 0 || pkg.DriversInfCount > 0;
            StartRestoreBtn.IsEnabled = hasAnything;

            AppendLog(hasAnything
                ? $"Encontrados {pkg.Items.Count} item(ns), {pkg.CertificatesCount} certificado(s), {pkg.WifiCount} perfil(is) Wi-Fi e {pkg.DriversInfCount} driver(s)."
                : "Nenhum item reconhecido nesta pasta. Certifique-se de selecionar a pasta 'Backup_Nyshimura_...' correta.");
        }
        finally
        {
            ScanRestoreBtn.IsEnabled = true;
        }
    }

    private async void StartRestoreBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_currentRestorePackage == null)
        {
            AppendLog("Analise uma pasta de backup primeiro.");
            return;
        }

        var selectedCount = _currentRestorePackage.Items.Count(i => i.IsSelected);
        var confirm = MessageBox.Show(
            $"Deseja restaurar {selectedCount} item(ns) selecionados para o perfil atual ({Environment.UserName}) neste computador?\n\n" +
            "Os arquivos serão copiados sem apagar arquivos já existentes no novo PC.",
            "Nyshimura Diag — Restaurar Backup no Novo PC", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        StartRestoreBtn.IsEnabled = false;
        try
        {
            var (_, summary) = await _service.RunRestoreToNewPcAsync(
                _currentRestorePackage,
                RestoreCertsCheck.IsChecked == true,
                RestoreWifiCheck.IsChecked == true,
                RestoreDriversCheck.IsChecked == true,
                new Progress<string>(AppendLog),
                CancellationToken.None);

            MessageBox.Show(summary, "Restauração Concluída", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        finally
        {
            StartRestoreBtn.IsEnabled = true;
        }
    }

    // ================= AI AUTO-PREFILL INTEGRATION =================

    public async Task ApplyAiPresetAsync(AiActionLink action)
    {
        // 1. Switch to requested tab
        var tab = action.GetParam("tab")?.ToLowerInvariant();
        if (tab == "restore" || tab == "restaurar")
            BackupTabControl.SelectedIndex = 1;
        else if (tab == "vss" || tab == "clonagem")
            BackupTabControl.SelectedIndex = 2;
        else if (tab == "usb" || tab == "pendrive")
            BackupTabControl.SelectedIndex = 3;
        else
            BackupTabControl.SelectedIndex = 0;

        // 2. If restore tab with optional source path
        if (BackupTabControl.SelectedIndex == 1)
        {
            var src = action.GetParam("source") ?? action.GetParam("path");
            if (!string.IsNullOrWhiteSpace(src))
            {
                var expanded = ExpandCustomPath(src);
                RestoreSourcePathBox.Text = expanded;
                if (Directory.Exists(expanded))
                    await InspectRestoreFolderAsync(expanded);
            }
            AppendLog("✨ Assistente IA abriu a aba de Restauração de Backup para Novo PC.");
            return;
        }

        // 3. Smart Backup auto-prefill
        if (BackupTabControl.SelectedIndex == 0)
        {
            if (BackupDestQuickCombo.Items.Count == 0)
                PopulateDrives();
            if (!_targetsLoaded)
                await ScanTargetsAsync();

            var preset = action.GetParam("preset")?.ToLowerInvariant();
            var itemsParam = action.GetParam("items")?.ToLowerInvariant();

            if (!string.IsNullOrWhiteSpace(preset))
            {
                foreach (var t in _targets)
                {
                    t.IsSelected = preset switch
                    {
                        "all" or "completo" or "tudo" => true,
                        "profile" or "perfil" => t.Category.Equals("Perfil do Usuário", StringComparison.OrdinalIgnoreCase),
                        "rfb" or "receita" => t.Category.Equals("Receita Federal", StringComparison.OrdinalIgnoreCase),
                        "appdata" => t.Category.Equals("AppData & Programas", StringComparison.OrdinalIgnoreCase),
                        "browsers" or "navegadores" => t.Category.Equals("Navegadores", StringComparison.OrdinalIgnoreCase),
                        _ => t.IsSelected
                    };
                }
            }

            if (!string.IsNullOrWhiteSpace(itemsParam))
            {
                var tokens = itemsParam.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                foreach (var t in _targets)
                {
                    t.IsSelected = tokens.Any(tok =>
                        t.Id.Equals(tok, StringComparison.OrdinalIgnoreCase) ||
                        t.Name.Contains(tok, StringComparison.OrdinalIgnoreCase) ||
                        t.Category.Contains(tok, StringComparison.OrdinalIgnoreCase));
                }
            }

            BackupTargetsGrid.ItemsSource = null;
            BackupTargetsGrid.ItemsSource = _targets;

            var dest = action.GetParam("dest") ?? action.GetParam("destino");
            if (!string.IsNullOrWhiteSpace(dest))
                BackupDestPathBox.Text = ExpandCustomPath(dest);

            if (bool.TryParse(action.GetParam("certs"), out var certs))
                BackupCertsCheck.IsChecked = certs;
            if (bool.TryParse(action.GetParam("wifi"), out var wifi))
                BackupWifiCheck.IsChecked = wifi;
            if (bool.TryParse(action.GetParam("drivers"), out var drivers))
                BackupDriversCheck.IsChecked = drivers;

            var selectedCount = _targets.Count(t => t.IsSelected);
            AppendLog($"✨ Preenchido automaticamente pelo Assistente IA: {selectedCount} item(ns) selecionados | Destino: {BackupDestPathBox.Text}. Confira e clique em 'Iniciar Backup Completo'!");
        }
    }

    private static string ExpandCustomPath(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var path = raw.Trim().Trim('"');
        path = path.Replace("%DESKTOP%", desktop, StringComparison.OrdinalIgnoreCase)
                   .Replace("%DOCUMENTS%", docs, StringComparison.OrdinalIgnoreCase)
                   .Replace("%USERPROFILE%", user, StringComparison.OrdinalIgnoreCase);
        path = Environment.ExpandEnvironmentVariables(path);

        if (path.Equals("Desktop", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("Area de Trabalho", StringComparison.OrdinalIgnoreCase) ||
            path.Equals("Área de Trabalho", StringComparison.OrdinalIgnoreCase))
            return desktop;

        return path;
    }

    private async void StartVssBtn_Click(object sender, RoutedEventArgs e)
    {
        var target = VssTargetCombo.SelectedItem?.ToString();
        if (string.IsNullOrWhiteSpace(target))
        {
            AppendLog("Conecte um HD externo ou segunda partição (diferente de C:) para salvar a Imagem VSS do Windows.");
            return;
        }

        var confirm = MessageBox.Show(
            $"Deseja criar uma Imagem Completa do Windows (com Cópia de Sombra VSS) na unidade {target}?\n\nO Windows continuará funcionando normalmente durante o processo.",
            "Nyshimura Diag — Imagem VSS", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        StartVssBtn.IsEnabled = false;
        try
        {
            var (ok, _) = await _service.CreateNativeVssSystemImageAsync(target, new Progress<string>(AppendLog), CancellationToken.None);
            AppendLog(ok ? $"✔ Imagem VSS do Windows salva com sucesso em {target}!" : "A criação da imagem VSS terminou com aviso (verifique espaço livre na unidade de destino).");
        }
        finally { StartVssBtn.IsEnabled = true; }
    }

    private async Task RefreshUsbAsync()
    {
        var usbs = await _service.ListRemovableUsbDrivesAsync();
        UsbDrivesCombo.ItemsSource = usbs;
        if (usbs.Count > 0) UsbDrivesCombo.SelectedIndex = 0;
    }

    private async void RefreshUsbBtn_Click(object sender, RoutedEventArgs e)
    {
        await RefreshUsbAsync();
        AppendLog($"Unidades USB removíveis detectadas: {UsbDrivesCombo.Items.Count}.");
    }

    private void PickIsoBtn_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Selecione a imagem ISO (Windows 10/11 ou UEFI)",
            Filter = "Imagens ISO (*.iso)|*.iso"
        };
        if (dlg.ShowDialog() == true)
            IsoPathBox.Text = dlg.FileName;
    }

    private async void CreateUsbBtn_Click(object sender, RoutedEventArgs e)
    {
        if (UsbDrivesCombo.SelectedItem is not RemovableUsbDriveItem usb)
        {
            AppendLog("Conecte um pendrive USB removível e clique em 'Atualizar USB'.");
            return;
        }
        var iso = IsoPathBox.Text.Trim();
        if (!File.Exists(iso))
        {
            AppendLog("Selecione um arquivo .ISO válido antes de gravar.");
            return;
        }

        var confirm = MessageBox.Show(
            $"ATENÇÃO: TODOS os dados do pendrive:\n\n{usb.DisplayName}\n\nserão APAGADOS para gravar a ISO:\n{Path.GetFileName(iso)}\n\nDeseja continuar?",
            "Confirmação de Segurança — Pendrive Bootável", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        CreateUsbBtn.IsEnabled = false;
        try
        {
            var (_, msg) = await _service.CreateNativeBootableUsbAsync(usb, iso, new Progress<string>(AppendLog), CancellationToken.None);
            AppendLog(msg);
        }
        finally { CreateUsbBtn.IsEnabled = true; }
    }

    private void OpenUrlBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Wpf.Ui.Controls.Button btn && btn.Tag is string url)
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    private async Task RefreshExternalToolButtonsAsync()
    {
        var (disk2vhd, ventoy, rufus) = await Task.Run(() => (
            _service.FindInstalledToolPath("Disk2vhd"),
            _service.FindInstalledToolPath("Ventoy.Ventoy"),
            _service.FindInstalledToolPath("Rufus.Rufus")
        ));

        UpdateToolButtonState(Disk2vhdBtn, Disk2vhdBtnText, disk2vhd != null,
            "▶ Abrir Disk2vhd (Instalado)", "⚡ Instalar Disk2vhd (Microsoft Sysinternals)");
        UpdateToolButtonState(VentoyBtn, VentoyBtnText, ventoy != null,
            "▶ Abrir Ventoy", "⚡ Instalar Ventoy");
        UpdateToolButtonState(RufusBtn, RufusBtnText, rufus != null,
            "▶ Abrir Rufus", "⚡ Instalar Rufus");
    }

    private static void UpdateToolButtonState(Wpf.Ui.Controls.Button btn, TextBlock label, bool installed, string openText, string installText)
    {
        label.Text = installed ? openText : installText;
        btn.Appearance = installed ? Wpf.Ui.Controls.ControlAppearance.Primary : Wpf.Ui.Controls.ControlAppearance.Secondary;
    }

    private async void InstallOrOpenTool_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Wpf.Ui.Controls.Button btn || btn.Tag is not string toolId) return;

        // 1. If already installed, open it directly!
        var existingExe = await Task.Run(() => _service.FindInstalledToolPath(toolId));
        if (!string.IsNullOrWhiteSpace(existingExe) && File.Exists(existingExe))
        {
            AppendLog($"▶ Abrindo {Path.GetFileName(existingExe)} ({existingExe})...");
            Process.Start(new ProcessStartInfo(existingExe) { UseShellExecute = true });
            return;
        }

        // 2. Otherwise install it and automatically flip the button to "Abrir"
        btn.IsEnabled = false;
        try
        {
            if (toolId.Equals("Disk2vhd", StringComparison.OrdinalIgnoreCase))
            {
                var (ok, _, msg) = await _service.InstallDisk2vhdOfficialAsync(new Progress<string>(AppendLog), CancellationToken.None);
                AppendLog(ok ? $"✔ {msg} Clique no botão novamente para abrir." : msg);
            }
            else
            {
                AppendLog($"Instalando {toolId} via WinGet...");
                var (ok, _) = await DriverService.RunProcessAsync("winget.exe",
                    $"install --id \"{toolId}\" -e --accept-package-agreements --accept-source-agreements",
                    new Progress<string>(AppendLog));
                AppendLog(ok ? $"✔ {toolId} instalado com sucesso!" : $"Instalação de {toolId} finalizada com aviso.");
            }

            await RefreshExternalToolButtonsAsync();
        }
        finally { btn.IsEnabled = true; }
    }
}
