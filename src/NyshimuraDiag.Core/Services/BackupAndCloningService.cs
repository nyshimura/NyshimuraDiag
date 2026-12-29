using System.IO.Compression;
using System.Management;
using System.Text;
using System.Text.Json;

namespace NyshimuraDiag.Core.Services;

public sealed class BackupTargetItem
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Category { get; init; } = ""; // Perfil, Receita Federal, AppData, Navegadores, Sistema
    public string SourcePath { get; init; } = "";
    public string RelativeDest { get; init; } = "";
    public bool Exists { get; set; }
    public double SizeMb { get; set; }
    public bool IsSelected { get; set; }
    public string SizeLabel => !Exists ? "Não encontrado" : (SizeMb >= 1024 ? $"{SizeMb / 1024.0:F2} GB" : $"{SizeMb:F1} MB");
}

public sealed class BackupManifest
{
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public string SourceMachineName { get; set; } = Environment.MachineName;
    public string SourceUserName { get; set; } = Environment.UserName;
    public List<BackupManifestItem> Items { get; set; } = new();
    public bool HasCertificates { get; set; }
    public bool HasWifi { get; set; }
    public bool HasDrivers { get; set; }
}

public sealed class BackupManifestItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string RelativeDest { get; set; } = "";
    public string OriginalSourcePath { get; set; } = "";
    public bool IsBookmarkFile { get; set; }
}

public sealed class RestoreTargetItem
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Category { get; init; } = "";
    public string BackupSourcePath { get; init; } = "";
    public string NewPcTargetPath { get; set; } = "";
    public bool IsBookmarkFile { get; init; }
    public double SizeMb { get; set; }
    public bool IsSelected { get; set; } = true;
    public string SizeLabel => SizeMb >= 1024 ? $"{SizeMb / 1024.0:F2} GB" : $"{SizeMb:F1} MB";
}

public sealed class RestorePackageInfo
{
    public string BackupFolder { get; init; } = "";
    public string SourceMachineName { get; init; } = "Desconhecido";
    public string SourceUserName { get; init; } = "Desconhecido";
    public DateTime? CreatedAt { get; init; }
    public bool HasManifest { get; init; }
    public List<RestoreTargetItem> Items { get; init; } = new();
    public string? CertificatesFolder { get; init; }
    public int CertificatesCount { get; init; }
    public string? WifiFolder { get; init; }
    public int WifiCount { get; init; }
    public string? DriversFolder { get; init; }
    public int DriversInfCount { get; init; }
}

public sealed class RemovableUsbDriveItem
{
    public int DiskNumber { get; init; }
    public string DriveLetter { get; init; } = "";
    public string Label { get; init; } = "";
    public string Model { get; init; } = "";
    public double SizeGb { get; init; }
    public string DisplayName => $"Disco {DiskNumber} ({DriveLetter}) — {Model} ({SizeGb:F1} GB) [{Label}]";
}

public sealed class BackupAndCloningService
{
    public Task<List<BackupTargetItem>> DiscoverBackupTargetsAsync()
    {
        return Task.Run(() =>
        {
            var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            var candidates = new List<BackupTargetItem>
            {
                // Perfil do Usuário
                Make("desktop", "Área de Trabalho (Desktop)", "Perfil do Usuário", Path.Combine(user, "Desktop"), "Perfil\\Desktop", true),
                Make("docs", "Meus Documentos", "Perfil do Usuário", Path.Combine(user, "Documents"), "Perfil\\Documents", true),
                Make("downloads", "Downloads", "Perfil do Usuário", Path.Combine(user, "Downloads"), "Perfil\\Downloads", true),
                Make("pics", "Imagens / Fotos", "Perfil do Usuário", Path.Combine(user, "Pictures"), "Perfil\\Pictures", true),
                Make("videos", "Vídeos", "Perfil do Usuário", Path.Combine(user, "Videos"), "Perfil\\Videos", false),
                Make("music", "Músicas", "Perfil do Usuário", Path.Combine(user, "Music"), "Perfil\\Music", false),

                // Receita Federal & Fiscais (Brasil)
                Make("rfb1", "Receita Federal (C:\\Arquivos de Programas RFB)", "Receita Federal", @"C:\Arquivos de Programas RFB", "ReceitaFederal\\ArquivosDeProgramasRFB", true),
                Make("rfb2", "Receita Federal x86 (Programas RFB)", "Receita Federal", @"C:\Program Files (x86)\Programas RFB", "ReceitaFederal\\ProgramasRFB_x86", true),
                Make("rfb3", "Receita Federal (C:\\RFB)", "Receita Federal", @"C:\RFB", "ReceitaFederal\\C_RFB", true),
                Make("rfb4", "Receita Federal (ProgramData\\RFB)", "Receita Federal", @"C:\ProgramData\RFB", "ReceitaFederal\\ProgramData_RFB", true),
                Make("rfb5", "Receita Federal (Perfil\\.rfb)", "Receita Federal", Path.Combine(user, ".rfb"), "ReceitaFederal\\User_rfb", true),

                // AppData & Ferramentas de Trabalho
                Make("adobe", "Adobe (Presets / Configs AppData)", "AppData & Programas", Path.Combine(appData, "Adobe"), "AppData\\Adobe", true),
                Make("antigravity", "Antigravity / Gemini (.gemini)", "AppData & Programas", Path.Combine(user, ".gemini"), "AppData\\Antigravity_Gemini", true),
                Make("agents", "Skills & Agentes (.agents)", "AppData & Programas", Path.Combine(user, ".agents"), "AppData\\Agents", true),
                Make("vscode", "VS Code (Configurações & Snippets)", "AppData & Programas", Path.Combine(appData, "Code", "User"), "AppData\\VSCode_User", true),
                Make("obs", "OBS Studio (Cenas & Perfis)", "AppData & Programas", Path.Combine(appData, "obs-studio"), "AppData\\OBS_Studio", true),

                // Favoritos de Navegadores
                Make("chrome_bm", "Google Chrome (Favoritos)", "Navegadores", Path.Combine(localApp, @"Google\Chrome\User Data\Default"), "Navegadores\\Chrome_Default", true),
                Make("edge_bm", "Microsoft Edge (Favoritos)", "Navegadores", Path.Combine(localApp, @"Microsoft\Edge\User Data\Default"), "Navegadores\\Edge_Default", true),
                Make("firefox_bm", "Mozilla Firefox (Perfis)", "Navegadores", Path.Combine(appData, @"Mozilla\Firefox\Profiles"), "Navegadores\\Firefox_Profiles", true),
                Make("brave_bm", "Brave Browser (Favoritos)", "Navegadores", Path.Combine(localApp, @"BraveSoftware\Brave-Browser\User Data\Default"), "Navegadores\\Brave_Default", false)
            };

            foreach (var item in candidates)
            {
                item.Exists = Directory.Exists(item.SourcePath);
                if (item.Exists)
                    item.SizeMb = EstimateDirectorySizeMb(item.SourcePath, item.Category == "Navegadores");
                else
                    item.IsSelected = false;
            }

            return candidates.Where(c => c.Exists).ToList();
        });
    }

    private static BackupTargetItem Make(string id, string name, string cat, string src, string rel, bool sel) =>
        new() { Id = id, Name = name, Category = cat, SourcePath = src, RelativeDest = rel, IsSelected = sel };

    private static double EstimateDirectorySizeMb(string path, bool bookmarksOnly)
    {
        try
        {
            if (bookmarksOnly)
            {
                var bm = Path.Combine(path, "Bookmarks");
                if (File.Exists(bm)) return Math.Round(new FileInfo(bm).Length / (1024.0 * 1024.0), 2);
            }

            long total = 0;
            int filesChecked = 0;
            foreach (var file in Directory.EnumerateFiles(path, "*", new System.IO.EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true }))
            {
                try { total += new FileInfo(file).Length; } catch { }
                filesChecked++;
                if (filesChecked > 15000) break; // fast cap so UI stays snappy
            }
            return Math.Round(total / (1024.0 * 1024.0), 1);
        }
        catch { return 0; }
    }

    public async Task<(bool Success, string BackupFolder)> RunSmartBackupAsync(
        IEnumerable<BackupTargetItem> targets,
        string destinationRoot,
        bool includeCertificates,
        bool includeWifiXml,
        bool includeDrivers,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        var backupFolder = Path.Combine(destinationRoot, $"Backup_Nyshimura_{Environment.MachineName}_{DateTime.Now:yyyyMMdd_HHmm}");
        Directory.CreateDirectory(backupFolder);

        var selected = targets.Where(t => t.IsSelected && t.Exists).ToList();
        var manifest = new BackupManifest
        {
            CreatedAt = DateTime.Now,
            SourceMachineName = Environment.MachineName,
            SourceUserName = Environment.UserName,
            HasCertificates = includeCertificates,
            HasWifi = includeWifiXml,
            HasDrivers = includeDrivers
        };

        var restoreScript = new StringBuilder();
        restoreScript.AppendLine("@echo off");
        restoreScript.AppendLine("title Nyshimura Diag - Restaurar Backup");
        restoreScript.AppendLine("echo Restaurando arquivos de backup...");

        int idx = 0;
        foreach (var item in selected)
        {
            ct.ThrowIfCancellationRequested();
            idx++;
            var dest = Path.Combine(backupFolder, item.RelativeDest);
            Directory.CreateDirectory(dest);
            progress?.Report($"[{idx}/{selected.Count}] Copiando {item.Name}...");

            bool isBookmarkOnly = item.Category == "Navegadores" && File.Exists(Path.Combine(item.SourcePath, "Bookmarks"));
            if (isBookmarkOnly)
            {
                File.Copy(Path.Combine(item.SourcePath, "Bookmarks"), Path.Combine(dest, "Bookmarks"), true);
                progress?.Report($"  ✔ Favoritos salvos: {item.Name}");
            }
            else
            {
                // Native multithreaded Robocopy (tolerant to locked files)
                await DriverService.RunProcessAsync("robocopy.exe",
                    $"\"{item.SourcePath}\" \"{dest}\" /E /MT:8 /R:1 /W:1 /NP /NFL /NDL /XD Cache \"Code Cache\" GPUCache Temp",
                    null, ct);
                progress?.Report($"  ✔ Concluído: {item.Name}");
            }

            manifest.Items.Add(new BackupManifestItem
            {
                Id = item.Id,
                Name = item.Name,
                Category = item.Category,
                RelativeDest = item.RelativeDest,
                OriginalSourcePath = item.SourcePath,
                IsBookmarkFile = isBookmarkOnly
            });

            restoreScript.AppendLine($"robocopy \"%~dp0{item.RelativeDest}\" \"{item.SourcePath}\" /E /MT:8 /R:1 /W:1");
        }

        if (includeCertificates)
        {
            progress?.Report("Buscando Certificados Digitais A1 (.pfx / .p12)...");
            var certDir = Path.Combine(backupFolder, "Certificados_Digitais");
            Directory.CreateDirectory(certDir);
            int certCount = 0;
            var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (var root in new[] { Path.Combine(user, "Desktop"), Path.Combine(user, "Documents"), Path.Combine(user, "Downloads") })
            {
                if (!Directory.Exists(root)) continue;
                foreach (var f in Directory.EnumerateFiles(root, "*.*", new System.IO.EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true }))
                {
                    if (f.EndsWith(".pfx", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".p12", StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.Copy(f, Path.Combine(certDir, Path.GetFileName(f)), true); certCount++; } catch { }
                    }
                }
            }
            progress?.Report($"  ✔ {certCount} certificado(s) digital(is) encontrado(s) e copiado(s).");
        }

        if (includeWifiXml)
        {
            progress?.Report("Exportando perfis e senhas de Wi-Fi...");
            var wifiDir = Path.Combine(backupFolder, "WiFi_Senhas");
            Directory.CreateDirectory(wifiDir);
            await DriverService.RunProcessAsync("netsh.exe", $"wlan export profile key=clear folder=\"{wifiDir}\"", null, ct);
            progress?.Report("  ✔ Senhas Wi-Fi exportadas em XML.");
        }

        if (includeDrivers)
        {
            progress?.Report("Exportando drivers instalados (pnputil)...");
            var drvDir = Path.Combine(backupFolder, "Drivers_Backup");
            Directory.CreateDirectory(drvDir);
            await DriverService.RunProcessAsync("pnputil.exe", $"/export-driver * \"{drvDir}\"", null, ct);
            progress?.Report("  ✔ Backup de drivers concluído.");
        }

        restoreScript.AppendLine("echo Restauracao concluida!");
        restoreScript.AppendLine("pause");
        File.WriteAllText(Path.Combine(backupFolder, "Restaurar_Backup.bat"), restoreScript.ToString());
        File.WriteAllText(
            Path.Combine(backupFolder, "nyshimura_backup_manifest.json"),
            JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));

        progress?.Report($"✔ BACKUP COMPLETO FINALIZADO EM: {backupFolder}");
        return (true, backupFolder);
    }

    private static string ResolveNewPcTargetPath(string id, string fallbackOriginalPath)
    {
        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        return id switch
        {
            "desktop" => Path.Combine(user, "Desktop"),
            "docs" => Path.Combine(user, "Documents"),
            "downloads" => Path.Combine(user, "Downloads"),
            "pics" => Path.Combine(user, "Pictures"),
            "videos" => Path.Combine(user, "Videos"),
            "music" => Path.Combine(user, "Music"),
            "rfb1" => @"C:\Arquivos de Programas RFB",
            "rfb2" => @"C:\Program Files (x86)\Programas RFB",
            "rfb3" => @"C:\RFB",
            "rfb4" => @"C:\ProgramData\RFB",
            "rfb5" => Path.Combine(user, ".rfb"),
            "adobe" => Path.Combine(appData, "Adobe"),
            "antigravity" => Path.Combine(user, ".gemini"),
            "agents" => Path.Combine(user, ".agents"),
            "vscode" => Path.Combine(appData, "Code", "User"),
            "obs" => Path.Combine(appData, "obs-studio"),
            "chrome_bm" => Path.Combine(localApp, @"Google\Chrome\User Data\Default"),
            "edge_bm" => Path.Combine(localApp, @"Microsoft\Edge\User Data\Default"),
            "firefox_bm" => Path.Combine(appData, @"Mozilla\Firefox\Profiles"),
            "brave_bm" => Path.Combine(localApp, @"BraveSoftware\Brave-Browser\User Data\Default"),
            _ => !string.IsNullOrWhiteSpace(fallbackOriginalPath) ? fallbackOriginalPath : Path.Combine(user, "Desktop", "Restaurado")
        };
    }

    /// <summary>
    /// Inspects a Nyshimura Diag backup folder (with or without manifest) and maps all discovered items
    /// to the NEW PC's current user profile so restoration works even when the Windows username changed.
    /// </summary>
    public Task<RestorePackageInfo> InspectBackupForRestoreAsync(string backupFolder)
    {
        return Task.Run(() =>
        {
            var items = new List<RestoreTargetItem>();
            string machine = "Desconhecido";
            string user = "Desconhecido";
            DateTime? createdAt = null;
            bool hasManifest = false;

            var manifestPath = Path.Combine(backupFolder, "nyshimura_backup_manifest.json");
            if (File.Exists(manifestPath))
            {
                try
                {
                    var manifest = JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(manifestPath));
                    if (manifest != null)
                    {
                        hasManifest = true;
                        machine = string.IsNullOrWhiteSpace(manifest.SourceMachineName) ? "Desconhecido" : manifest.SourceMachineName;
                        user = string.IsNullOrWhiteSpace(manifest.SourceUserName) ? "Desconhecido" : manifest.SourceUserName;
                        createdAt = manifest.CreatedAt;

                        foreach (var m in manifest.Items)
                        {
                            var srcDir = Path.Combine(backupFolder, m.RelativeDest);
                            if (!Directory.Exists(srcDir)) continue;
                            items.Add(new RestoreTargetItem
                            {
                                Id = m.Id,
                                Name = m.Name,
                                Category = m.Category,
                                BackupSourcePath = srcDir,
                                NewPcTargetPath = ResolveNewPcTargetPath(m.Id, m.OriginalSourcePath),
                                IsBookmarkFile = m.IsBookmarkFile,
                                SizeMb = EstimateDirectorySizeMb(srcDir, m.IsBookmarkFile),
                                IsSelected = true
                            });
                        }
                    }
                }
                catch { }
            }

            // Fallback auto-discovery for older backups without manifest
            if (items.Count == 0)
            {
                var knownMap = new (string Id, string Name, string Category, string Rel, bool Bookmark)[]
                {
                    ("desktop", "Área de Trabalho (Desktop)", "Perfil do Usuário", @"Perfil\Desktop", false),
                    ("docs", "Meus Documentos", "Perfil do Usuário", @"Perfil\Documents", false),
                    ("downloads", "Downloads", "Perfil do Usuário", @"Perfil\Downloads", false),
                    ("pics", "Imagens / Fotos", "Perfil do Usuário", @"Perfil\Pictures", false),
                    ("videos", "Vídeos", "Perfil do Usuário", @"Perfil\Videos", false),
                    ("music", "Músicas", "Perfil do Usuário", @"Perfil\Music", false),
                    ("rfb1", "Receita Federal (Arquivos de Programas RFB)", "Receita Federal", @"ReceitaFederal\ArquivosDeProgramasRFB", false),
                    ("rfb2", "Receita Federal x86 (Programas RFB)", "Receita Federal", @"ReceitaFederal\ProgramasRFB_x86", false),
                    ("rfb3", "Receita Federal (C:\\RFB)", "Receita Federal", @"ReceitaFederal\C_RFB", false),
                    ("rfb4", "Receita Federal (ProgramData\\RFB)", "Receita Federal", @"ReceitaFederal\ProgramData_RFB", false),
                    ("rfb5", "Receita Federal (Perfil\\.rfb)", "Receita Federal", @"ReceitaFederal\User_rfb", false),
                    ("adobe", "Adobe (Presets / Configs AppData)", "AppData & Programas", @"AppData\Adobe", false),
                    ("antigravity", "Antigravity / Gemini (.gemini)", "AppData & Programas", @"AppData\Antigravity_Gemini", false),
                    ("agents", "Skills & Agentes (.agents)", "AppData & Programas", @"AppData\Agents", false),
                    ("vscode", "VS Code (Configurações & Snippets)", "AppData & Programas", @"AppData\VSCode_User", false),
                    ("obs", "OBS Studio (Cenas & Perfis)", "AppData & Programas", @"AppData\OBS_Studio", false),
                    ("chrome_bm", "Google Chrome (Favoritos)", "Navegadores", @"Navegadores\Chrome_Default", true),
                    ("edge_bm", "Microsoft Edge (Favoritos)", "Navegadores", @"Navegadores\Edge_Default", true),
                    ("firefox_bm", "Mozilla Firefox (Perfis)", "Navegadores", @"Navegadores\Firefox_Profiles", false),
                    ("brave_bm", "Brave Browser (Favoritos)", "Navegadores", @"Navegadores\Brave_Default", true)
                };

                foreach (var k in knownMap)
                {
                    var srcDir = Path.Combine(backupFolder, k.Rel);
                    if (!Directory.Exists(srcDir)) continue;
                    bool isBm = k.Bookmark && File.Exists(Path.Combine(srcDir, "Bookmarks"));
                    items.Add(new RestoreTargetItem
                    {
                        Id = k.Id,
                        Name = k.Name,
                        Category = k.Category,
                        BackupSourcePath = srcDir,
                        NewPcTargetPath = ResolveNewPcTargetPath(k.Id, ""),
                        IsBookmarkFile = isBm,
                        SizeMb = EstimateDirectorySizeMb(srcDir, isBm),
                        IsSelected = true
                    });
                }
            }

            string? certDir = Path.Combine(backupFolder, "Certificados_Digitais");
            int certCount = 0;
            if (Directory.Exists(certDir))
                certCount = Directory.EnumerateFiles(certDir, "*.*")
                    .Count(f => f.EndsWith(".pfx", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".p12", StringComparison.OrdinalIgnoreCase));
            else
                certDir = null;

            string? wifiDir = Path.Combine(backupFolder, "WiFi_Senhas");
            int wifiCount = 0;
            if (Directory.Exists(wifiDir))
                wifiCount = Directory.EnumerateFiles(wifiDir, "*.xml").Count();
            else
                wifiDir = null;

            string? drvDir = Path.Combine(backupFolder, "Drivers_Backup");
            int drvCount = 0;
            if (Directory.Exists(drvDir))
                drvCount = Directory.EnumerateFiles(drvDir, "*.inf", new System.IO.EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true }).Count();
            else
                drvDir = null;

            return new RestorePackageInfo
            {
                BackupFolder = backupFolder,
                SourceMachineName = machine,
                SourceUserName = user,
                CreatedAt = createdAt,
                HasManifest = hasManifest,
                Items = items,
                CertificatesFolder = certDir,
                CertificatesCount = certCount,
                WifiFolder = wifiDir,
                WifiCount = wifiCount,
                DriversFolder = drvDir,
                DriversInfCount = drvCount
            };
        });
    }

    public async Task<(bool Success, string Summary)> RunRestoreToNewPcAsync(
        RestorePackageInfo package,
        bool restoreCertificates,
        bool restoreWifi,
        bool restoreDrivers,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        var selected = package.Items.Where(i => i.IsSelected && Directory.Exists(i.BackupSourcePath)).ToList();
        int idx = 0;
        int restoredFolders = 0;

        foreach (var item in selected)
        {
            ct.ThrowIfCancellationRequested();
            idx++;
            Directory.CreateDirectory(item.NewPcTargetPath);
            progress?.Report($"[{idx}/{selected.Count}] Restaurando {item.Name} → {item.NewPcTargetPath}...");

            var bmSrc = Path.Combine(item.BackupSourcePath, "Bookmarks");
            if (item.IsBookmarkFile && File.Exists(bmSrc))
            {
                var bmDest = Path.Combine(item.NewPcTargetPath, "Bookmarks");
                if (File.Exists(bmDest))
                {
                    try { File.Copy(bmDest, bmDest + $".bak_{DateTime.Now:yyyyMMdd_HHmm}", true); } catch { }
                }
                File.Copy(bmSrc, bmDest, true);
                progress?.Report($"  ✔ Favoritos restaurados: {item.Name}");
            }
            else
            {
                // Copy without deleting existing files on the new PC (/E without /MIR)
                await DriverService.RunProcessAsync("robocopy.exe",
                    $"\"{item.BackupSourcePath}\" \"{item.NewPcTargetPath}\" /E /MT:8 /R:1 /W:1 /NP /NFL /NDL",
                    null, ct);
                progress?.Report($"  ✔ Restaurado: {item.Name}");
            }
            restoredFolders++;
        }

        if (restoreCertificates && !string.IsNullOrWhiteSpace(package.CertificatesFolder) && Directory.Exists(package.CertificatesFolder))
        {
            var destCerts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "Certificados_Restaurados");
            Directory.CreateDirectory(destCerts);
            int copied = 0;
            foreach (var f in Directory.EnumerateFiles(package.CertificatesFolder, "*.*"))
            {
                if (f.EndsWith(".pfx", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".p12", StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Copy(f, Path.Combine(destCerts, Path.GetFileName(f)), true); copied++; } catch { }
                }
            }
            progress?.Report($"  ✔ {copied} certificado(s) copiado(s) para: {destCerts} (dê duplo clique para instalar com sua senha).");
        }

        if (restoreWifi && !string.IsNullOrWhiteSpace(package.WifiFolder) && Directory.Exists(package.WifiFolder))
        {
            progress?.Report("Importando perfis e senhas de Wi-Fi...");
            int wifiOk = 0;
            foreach (var xml in Directory.EnumerateFiles(package.WifiFolder, "*.xml"))
            {
                ct.ThrowIfCancellationRequested();
                var (ok, _) = await DriverService.RunProcessAsync("netsh.exe", $"wlan add profile filename=\"{xml}\" user=all", null, ct);
                if (ok) wifiOk++;
            }
            progress?.Report($"  ✔ {wifiOk} rede(s) Wi-Fi restaurada(s) no Windows.");
        }

        if (restoreDrivers && !string.IsNullOrWhiteSpace(package.DriversFolder) && Directory.Exists(package.DriversFolder))
        {
            progress?.Report("Instalando drivers salvos no novo PC (pnputil)...");
            await DriverService.RunProcessAsync("pnputil.exe", $"/add-driver \"{package.DriversFolder}\\*.inf\" /subdirs /install", progress, ct);
            progress?.Report("  ✔ Importação de drivers finalizada.");
        }

        var summary = $"✔ RESTAURAÇÃO CONCLUÍDA NO NOVO PC! ({restoredFolders} pasta(s)/item(ns) restaurados para o perfil {Environment.UserName})";
        progress?.Report(summary);
        return (true, summary);
    }

    /// <summary>
    /// Native Windows Live System Image using Volume Shadow Copy (VSS) via wbAdmin.exe.
    /// Captures running Windows (C: + EFI/System Reserved) without shutting down!
    /// </summary>
    public Task<(bool Success, string Output)> CreateNativeVssSystemImageAsync(string targetDriveLetter, IProgress<string>? progress, CancellationToken ct)
    {
        var cleanTarget = targetDriveLetter.TrimEnd('\\');
        progress?.Report($"Iniciando Imagem Completa do Windows com Cópia de Sombra (VSS) para {cleanTarget}...");
        progress?.Report("Isso inclui a partição de boot (EFI), recuperação e todo o disco C: com o Windows ligado.");
        return DriverService.RunProcessAsync("wbadmin.exe",
            $"start backup -backupTarget:{cleanTarget} -include:C: -allCritical -vssFull -quiet",
            progress, ct);
    }

    /// <summary>
    /// Lists ONLY removable USB drives (safety-filtered so internal HDDs/SSDs can NEVER be selected).
    /// </summary>
    public Task<List<RemovableUsbDriveItem>> ListRemovableUsbDrivesAsync()
    {
        return Task.Run(() =>
        {
            var list = new List<RemovableUsbDriveItem>();
            try
            {
                using var diskSearcher = new ManagementObjectSearcher("SELECT Index, Model, Size, InterfaceType, MediaType FROM Win32_DiskDrive WHERE InterfaceType='USB'");
                foreach (ManagementObject disk in diskSearcher.Get())
                {
                    int diskIdx = Convert.ToInt32(disk["Index"] ?? -1);
                    if (diskIdx < 0) continue;
                    string model = disk["Model"]?.ToString()?.Trim() ?? "Pendrive USB";
                    double sizeGb = Math.Round(Convert.ToUInt64(disk["Size"] ?? 0UL) / 1073741824.0, 1);

                    string letter = "";
                    string label = "USB";
                    try
                    {
                        using var partSearcher = new ManagementObjectSearcher($"ASSOCIATORS OF {{Win32_DiskDrive.DeviceID='\\\\.\\PHYSICALDRIVE{diskIdx}'}} WHERE AssocClass=Win32_DiskDriveToDiskPartition");
                        foreach (ManagementObject part in partSearcher.Get())
                        {
                            using var logSearcher = new ManagementObjectSearcher($"ASSOCIATORS OF {{Win32_DiskPartition.DeviceID='{part["DeviceID"]}'}} WHERE AssocClass=Win32_LogicalDiskToPartition");
                            foreach (ManagementObject log in logSearcher.Get())
                            {
                                letter = log["DeviceID"]?.ToString() ?? "";
                                label = log["VolumeName"]?.ToString() ?? "USB";
                            }
                        }
                    }
                    catch { }

                    list.Add(new RemovableUsbDriveItem
                    {
                        DiskNumber = diskIdx,
                        DriveLetter = string.IsNullOrEmpty(letter) ? "(Sem letra)" : letter,
                        Label = string.IsNullOrWhiteSpace(label) ? "Sem rótulo" : label,
                        Model = model,
                        SizeGb = sizeGb
                    });
                }
            }
            catch { }
            return list;
        });
    }

    /// <summary>
    /// Native Windows UEFI Bootable USB Creator using diskpart + Mount-DiskImage + robocopy.
    /// </summary>
    public async Task<(bool Success, string Message)> CreateNativeBootableUsbAsync(
        RemovableUsbDriveItem usbDrive,
        string isoPath,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        if (!File.Exists(isoPath))
            return (false, "Arquivo ISO não encontrado.");

        var scriptPath = Path.Combine(Path.GetTempPath(), $"nyshimura_dp_{Guid.NewGuid():N}.txt");
        try
        {
            progress?.Report($"[1/4] Preparando Pendrive USB Disco {usbDrive.DiskNumber} ({usbDrive.Model}) via diskpart...");
            var dpScript = $@"select disk {usbDrive.DiskNumber}
clean
create partition primary
select partition 1
active
format fs=ntfs quick label=NYSHIMURA_BOOT
assign
exit";
            File.WriteAllText(scriptPath, dpScript);
            var (dpOk, _) = await DriverService.RunProcessAsync("diskpart.exe", $"/s \"{scriptPath}\"", progress, ct);
            if (!dpOk) return (false, "Falha ao formatar o pendrive via diskpart.");

            await Task.Delay(1500, ct);

            // Discover newly assigned drive letter for NYSHIMURA_BOOT
            var targetDrive = DriveInfo.GetDrives().FirstOrDefault(d => d.IsReady && d.VolumeLabel.Equals("NYSHIMURA_BOOT", StringComparison.OrdinalIgnoreCase));
            if (targetDrive == null)
                return (false, "Pendrive formatado, mas a letra da unidade não foi detectada automaticamente.");

            progress?.Report($"[2/4] Montando imagem ISO: {Path.GetFileName(isoPath)}...");
            var psMount = $"$img = Mount-DiskImage -ImagePath '{isoPath.Replace("'", "''")}' -PassThru; ($img | Get-Volume).DriveLetter";
            var (_, mountOut) = await DriverService.RunProcessAsync("powershell.exe", $"-NoProfile -Command \"{psMount}\"", null, ct);
            var isoLetter = mountOut.Trim().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).LastOrDefault()?.Trim();
            if (string.IsNullOrWhiteSpace(isoLetter) || isoLetter.Length > 2)
                return (false, "Não foi possível montar a imagem ISO.");

            var isoRoot = $"{isoLetter[0]}:\\";
            try
            {
                progress?.Report($"[3/4] Copiando arquivos de {isoRoot} para {targetDrive.Name} (pode levar alguns minutos)...");
                await DriverService.RunProcessAsync("robocopy.exe", $"\"{isoRoot}\" \"{targetDrive.Name}\" /E /MT:8 /R:1 /W:1 /NP /NFL /NDL", null, ct);

                var bootsect = Path.Combine(isoRoot, "boot", "bootsect.exe");
                if (File.Exists(bootsect))
                {
                    progress?.Report($"[4/4] Gravando setor de boot em {targetDrive.Name}...");
                    await DriverService.RunProcessAsync(bootsect, $"/nt60 {targetDrive.Name.TrimEnd('\\')}", progress, ct);
                }
            }
            finally
            {
                var psDismount = $"Dismount-DiskImage -ImagePath '{isoPath.Replace("'", "''")}'";
                await DriverService.RunProcessAsync("powershell.exe", $"-NoProfile -Command \"{psDismount}\"", null, CancellationToken.None);
            }

            progress?.Report($"✔ Pendrive Bootável criado com sucesso em {targetDrive.Name}!");
            return (true, $"Pendrive Bootável pronto em {targetDrive.Name}!");
        }
        finally
        {
            try { if (File.Exists(scriptPath)) File.Delete(scriptPath); } catch { }
        }
    }

    /// <summary>
    /// Detects if Disk2vhd, Ventoy or Rufus is already installed on this PC and returns its executable path.
    /// </summary>
    public string? FindInstalledToolPath(string toolId)
    {
        var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var progFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var wingetPkgs = Path.Combine(localApp, "Microsoft", "WinGet", "Packages");
        var wingetLinks = Path.Combine(localApp, "Microsoft", "WinGet", "Links");

        if (toolId.Equals("Disk2vhd", StringComparison.OrdinalIgnoreCase) ||
            toolId.Equals("Microsoft.Sysinternals.Disk2vhd", StringComparison.OrdinalIgnoreCase))
        {
            var localDir = Path.Combine(localApp, "NyshimuraDiag", "Tools", "Disk2vhd");
            foreach (var name in new[] { "disk2vhd64.exe", "disk2vhd.exe" })
            {
                var p = Path.Combine(localDir, name);
                if (File.Exists(p)) return p;
            }
            foreach (var root in new[] { wingetLinks, wingetPkgs, progFiles, progFilesX86 })
            {
                var found = SearchExeSafe(root, "disk2vhd64.exe") ?? SearchExeSafe(root, "disk2vhd.exe");
                if (found != null) return found;
            }
            return FindInSystemPath("disk2vhd64.exe") ?? FindInSystemPath("disk2vhd.exe");
        }

        if (toolId.Equals("Ventoy.Ventoy", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var root in new[] { wingetLinks, wingetPkgs, progFiles, progFilesX86 })
            {
                var found = SearchExeSafe(root, "Ventoy2Disk.exe");
                if (found != null) return found;
            }
            return FindInSystemPath("Ventoy2Disk.exe");
        }

        if (toolId.Equals("Rufus.Rufus", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var root in new[] { wingetLinks, wingetPkgs, progFiles, progFilesX86 })
            {
                var found = SearchExeSafe(root, "rufus*.exe");
                if (found != null) return found;
            }
            return FindInSystemPath("rufus.exe");
        }

        return null;
    }

    private static string? SearchExeSafe(string rootDir, string pattern)
    {
        if (string.IsNullOrWhiteSpace(rootDir) || !Directory.Exists(rootDir)) return null;
        try
        {
            // Direct hit first
            var direct = Directory.EnumerateFiles(rootDir, pattern, SearchOption.TopDirectoryOnly).FirstOrDefault();
            if (direct != null) return direct;

            // Only recurse inside WinGet\Packages or matching vendor folders so scan stays instant
            foreach (var sub in Directory.EnumerateDirectories(rootDir))
            {
                var name = Path.GetFileName(sub);
                if (rootDir.EndsWith("Packages", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("Ventoy", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("Rufus", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("Sysinternals", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("Disk2vhd", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        var hit = Directory.EnumerateFiles(sub, pattern, new System.IO.EnumerationOptions
                        {
                            IgnoreInaccessible = true,
                            RecurseSubdirectories = true,
                            MaxRecursionDepth = 3
                        }).FirstOrDefault();
                        if (hit != null) return hit;
                    }
                    catch { }
                }
            }
        }
        catch { }
        return null;
    }

    private static string? FindInSystemPath(string exeName)
    {
        try
        {
            var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var full = Path.Combine(dir, exeName);
                if (File.Exists(full)) return full;
            }
        }
        catch { }
        return null;
    }

    /// <summary>
    /// Downloads and extracts the official Microsoft Sysinternals Disk2vhd ZIP directly
    /// (since Disk2vhd is not published as a standalone WinGet package).
    /// </summary>
    public async Task<(bool Success, string? ExePath, string Message)> InstallDisk2vhdOfficialAsync(IProgress<string>? progress, CancellationToken ct)
    {
        var toolsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NyshimuraDiag", "Tools", "Disk2vhd");
        Directory.CreateDirectory(toolsDir);
        var zipPath = Path.Combine(toolsDir, "Disk2vhd.zip");

        try
        {
            progress?.Report("Baixando Disk2vhd oficial direto da Microsoft Sysinternals (download.sysinternals.com)...");
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            using var resp = await http.GetAsync("https://download.sysinternals.com/files/Disk2vhd.zip", ct);
            resp.EnsureSuccessStatusCode();

            await using (var fs = File.Create(zipPath))
                await resp.Content.CopyToAsync(fs, ct);

            progress?.Report("Extraindo Disk2vhd...");
            ZipFile.ExtractToDirectory(zipPath, toolsDir, overwriteFiles: true);
            try { File.Delete(zipPath); } catch { }

            var exe = FindInstalledToolPath("Disk2vhd");
            if (exe != null)
            {
                progress?.Report($"✔ Disk2vhd instalado com sucesso em: {exe}");
                return (true, exe, "Disk2vhd instalado com sucesso!");
            }
            return (false, null, "Download concluído, mas o executável disk2vhd64.exe não foi encontrado.");
        }
        catch (Exception ex)
        {
            return (false, null, $"Erro ao baixar Disk2vhd oficial: {ex.Message}");
        }
    }
}
