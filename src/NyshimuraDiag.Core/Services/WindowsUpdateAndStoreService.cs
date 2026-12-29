using System.Text;
using NyshimuraDiag.Core.Models;

namespace NyshimuraDiag.Core.Services;

public sealed class WindowsUpdateAndStoreService
{
    public Task<List<WindowsUpdateItem>> SearchWindowsUpdatesAsync(IProgress<string>? progress)
    {
        return Task.Run(() =>
        {
            var results = new List<WindowsUpdateItem>();
            progress?.Report("Buscando atualizações do Windows via Windows Update Agent...");
            try
            {
                var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
                if (sessionType == null) return results;

                dynamic session = Activator.CreateInstance(sessionType)!;
                dynamic searcher = session.CreateUpdateSearcher();
                dynamic searchResult = searcher.Search("IsInstalled=0 and Type='Software' and IsHidden=0");

                int count = searchResult.Updates.Count;
                for (int i = 0; i < count; i++)
                {
                    dynamic u = searchResult.Updates.Item(i);
                    double sizeMb = 0;
                    try { sizeMb = Math.Round((double)u.MaxDownloadSize / (1024.0 * 1024.0), 1); } catch { }

                    results.Add(new WindowsUpdateItem
                    {
                        Id = u.Identity?.UpdateID?.ToString() ?? Guid.NewGuid().ToString(),
                        Title = u.Title?.ToString() ?? "Atualização do Windows",
                        Category = "Windows Update",
                        IsDriver = false,
                        SizeMb = sizeMb,
                        IsSelected = true,
                        Status = "Disponível"
                    });
                }
                progress?.Report($"Encontradas {results.Count} atualização(ões) pendentes do Windows.");
            }
            catch (Exception ex)
            {
                progress?.Report($"Aviso ao consultar Windows Update: {ex.Message}");
            }
            return results;
        });
    }

    public Task<(bool Success, string Message)> InstallSelectedUpdatesAsync(IEnumerable<string> updateIds, bool includeDrivers, IProgress<string>? progress)
    {
        return Task.Run(() =>
        {
            var idSet = new HashSet<string>(updateIds, StringComparer.OrdinalIgnoreCase);
            if (idSet.Count == 0) return (false, "Nenhuma atualização selecionada.");

            try
            {
                var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
                var colType = Type.GetTypeFromProgID("Microsoft.Update.UpdateColl");
                if (sessionType == null || colType == null)
                    return (false, "API Windows Update indisponível.");

                dynamic session = Activator.CreateInstance(sessionType)!;
                dynamic searcher = session.CreateUpdateSearcher();
                string query = includeDrivers ? "IsInstalled=0 and Type='Driver'" : "IsInstalled=0 and Type='Software' and IsHidden=0";
                dynamic searchResult = searcher.Search(query);

                dynamic toInstall = Activator.CreateInstance(colType)!;
                for (int i = 0; i < searchResult.Updates.Count; i++)
                {
                    dynamic u = searchResult.Updates.Item(i);
                    string id = u.Identity?.UpdateID?.ToString() ?? "";
                    if (idSet.Contains(id))
                    {
                        if (!u.EulaAccepted) u.AcceptEula();
                        toInstall.Add(u);
                    }
                }

                if (toInstall.Count == 0) return (false, "As atualizações selecionadas não estão mais pendentes.");

                progress?.Report($"Baixando {toInstall.Count} atualização(ões)...");
                dynamic downloader = session.CreateUpdateDownloader();
                downloader.Updates = toInstall;
                downloader.Download();

                progress?.Report($"Instalando {toInstall.Count} atualização(ões)... Aguarde.");
                dynamic installer = session.CreateUpdateInstaller();
                installer.Updates = toInstall;
                dynamic res = installer.Install();
                bool reboot = res.RebootRequired;
                string msg = reboot
                    ? "Instalação concluída! Reinicialização necessária para finalizar."
                    : "Atualizações instaladas com sucesso!";
                progress?.Report(msg);
                return (true, msg);
            }
            catch (Exception ex)
            {
                progress?.Report($"Erro ao instalar: {ex.Message}");
                return (false, ex.Message);
            }
        });
    }

    public List<WingetAppItem> GetCuratedStoreCatalog()
    {
        static string Icon(string domain) => $"https://www.google.com/s2/favicons?domain={domain}&sz=128";

        return new List<WingetAppItem>
        {
            // Navegadores
            new() { Id = "Google.Chrome", Name = "Google Chrome", Category = "Navegadores", Description = "Navegador rápido e popular do Google", IconUrl = Icon("google.com/chrome"), FallbackBadge = "CHR", AccentHex = "#4285F4" },
            new() { Id = "Mozilla.Firefox", Name = "Mozilla Firefox", Category = "Navegadores", Description = "Navegador open-source focado em privacidade", IconUrl = Icon("mozilla.org"), FallbackBadge = "FFX", AccentHex = "#FF7139" },
            new() { Id = "Brave.Brave", Name = "Brave Browser", Category = "Navegadores", Description = "Navegador com bloqueador de anúncios nativo", IconUrl = Icon("brave.com"), FallbackBadge = "BRV", AccentHex = "#FB542B" },

            // Essenciais
            new() { Id = "7zip.7zip", Name = "7-Zip", Category = "Essenciais", Description = "Compactador/descompactador leve e gratuito", IconUrl = Icon("7-zip.org"), FallbackBadge = "7Z", AccentHex = "#1E293B" },
            new() { Id = "RARLab.WinRAR", Name = "WinRAR", Category = "Essenciais", Description = "Compactador clássico RAR/ZIP", IconUrl = Icon("win-rar.com"), FallbackBadge = "RAR", AccentHex = "#7C3AED" },
            new() { Id = "Adobe.Acrobat.Reader.64-bit", Name = "Adobe Acrobat Reader", Category = "Essenciais", Description = "Leitor oficial de arquivos PDF", IconUrl = Icon("adobe.com"), FallbackBadge = "PDF", AccentHex = "#DC2626" },
            new() { Id = "VideoLAN.VLC", Name = "VLC Media Player", Category = "Mídia", Description = "Reprodutor universal de vídeos e áudio", IconUrl = Icon("videolan.org"), FallbackBadge = "VLC", AccentHex = "#F97316" },
            new() { Id = "AnyDeskSoftwareGmbH.AnyDesk", Name = "AnyDesk", Category = "Acesso Remoto", Description = "Suporte remoto rápido", IconUrl = Icon("anydesk.com"), FallbackBadge = "ANY", AccentHex = "#EF4444" },
            new() { Id = "RustDesk.RustDesk", Name = "RustDesk", Category = "Acesso Remoto", Description = "Acesso remoto gratuito e open-source", IconUrl = Icon("rustdesk.com"), FallbackBadge = "RST", AccentHex = "#2563EB" },

            // Runtimes & Bibliotecas
            new() { Id = "Microsoft.VCRedist.2015+.x64", Name = "Visual C++ 2015-2022 (x64)", Category = "Runtimes", Description = "Runtime essencial para jogos e apps Windows", IconUrl = Icon("visualstudio.microsoft.com"), FallbackBadge = "VC++", AccentHex = "#6366F1" },
            new() { Id = "Microsoft.VCRedist.2015+.x86", Name = "Visual C++ 2015-2022 (x86)", Category = "Runtimes", Description = "Runtime 32-bit para apps legados", IconUrl = Icon("visualstudio.microsoft.com"), FallbackBadge = "VC32", AccentHex = "#4F46E5" },
            new() { Id = "Microsoft.DotNet.DesktopRuntime.8", Name = ".NET 8 Desktop Runtime", Category = "Runtimes", Description = "Runtime moderno da Microsoft", IconUrl = Icon("dotnet.microsoft.com"), FallbackBadge = ".NET", AccentHex = "#7C3AED" },
            new() { Id = "Microsoft.DirectX", Name = "DirectX End-User Runtime", Category = "Runtimes", Description = "Bibliotecas DirectX para jogos e 3D", IconUrl = Icon("xbox.com"), FallbackBadge = "DX", AccentHex = "#10B981" },
            new() { Id = "Oracle.JavaRuntimeEnvironment", Name = "Java Runtime (JRE)", Category = "Runtimes", Description = "Ambiente Java para sistemas corporativos", IconUrl = Icon("java.com"), FallbackBadge = "JAVA", AccentHex = "#EA580C" },

            // Escritório & Comunicação
            new() { Id = "TheDocumentFoundation.LibreOffice", Name = "LibreOffice", Category = "Escritório", Description = "Suíte Office gratuita compatível com DOCX/XLSX", IconUrl = Icon("libreoffice.org"), FallbackBadge = "LIB", AccentHex = "#16A34A" },
            new() { Id = "WhatsApp.WhatsApp", Name = "WhatsApp Desktop", Category = "Comunicação", Description = "Mensageiro oficial para Windows", IconUrl = Icon("whatsapp.com"), FallbackBadge = "WPP", AccentHex = "#22C55E" },
            new() { Id = "Discord.Discord", Name = "Discord", Category = "Comunicação", Description = "Voz, vídeo e texto para equipes e gamers", IconUrl = Icon("discord.com"), FallbackBadge = "DSC", AccentHex = "#5865F2" },
            new() { Id = "Zoom.Zoom", Name = "Zoom Workplace", Category = "Comunicação", Description = "Videoconferências profissionais", IconUrl = Icon("zoom.us"), FallbackBadge = "ZOM", AccentHex = "#0EA5E9" },

            // Utilitários Técnicos & Monitoramento
            new() { Id = "CPUID.CPU-Z", Name = "CPU-Z", Category = "Utilitários", Description = "Detalhes técnicos de CPU, placa-mãe e RAM", IconUrl = Icon("cpuid.com"), FallbackBadge = "CPUZ", AccentHex = "#8B5CF6" },
            new() { Id = "TechPowerUp.GPU-Z", Name = "GPU-Z", Category = "Utilitários", Description = "Diagnóstico detalhado de placa de vídeo", IconUrl = Icon("techpowerup.com"), FallbackBadge = "GPUZ", AccentHex = "#DC2626" },
            new() { Id = "CrystalDewWorld.CrystalDiskInfo", Name = "CrystalDiskInfo", Category = "Utilitários", Description = "Monitor S.M.A.R.T. clássico de discos", IconUrl = Icon("crystalmark.info"), FallbackBadge = "CDI", AccentHex = "#0284C7" },
            new() { Id = "REALiX.HWiNFO", Name = "HWiNFO64", Category = "Utilitários", Description = "Análise profunda de sensores e hardware", IconUrl = Icon("hwinfo.com"), FallbackBadge = "HWI", AccentHex = "#0D9488" },
            new() { Id = "BleachBit.BleachBit", Name = "BleachBit", Category = "Utilitários", Description = "Limpeza profunda de sistema open-source", IconUrl = Icon("bleachbit.org"), FallbackBadge = "BB", AccentHex = "#0891B2" },
            new() { Id = "Microsoft.PowerToys", Name = "Microsoft PowerToys", Category = "Utilitários", Description = "Kit avançado de produtividade da Microsoft", IconUrl = Icon("microsoft.com"), FallbackBadge = "PT", AccentHex = "#2563EB" },
            new() { Id = "Notepad++.Notepad++", Name = "Notepad++", Category = "Utilitários", Description = "Editor de texto e código ultrarrápido", IconUrl = Icon("notepad-plus-plus.org"), FallbackBadge = "N++", AccentHex = "#65A30D" },

            // Mídia & Games
            new() { Id = "Spotify.Spotify", Name = "Spotify", Category = "Mídia", Description = "Streaming de música e podcasts", IconUrl = Icon("spotify.com"), FallbackBadge = "SPT", AccentHex = "#1DB954" },
            new() { Id = "OBSProject.OBSStudio", Name = "OBS Studio", Category = "Mídia", Description = "Gravação de tela e transmissão ao vivo", IconUrl = Icon("obsproject.com"), FallbackBadge = "OBS", AccentHex = "#334155" },
            new() { Id = "Valve.Steam", Name = "Steam", Category = "Games", Description = "Plataforma de jogos para PC", IconUrl = Icon("store.steampowered.com"), FallbackBadge = "STM", AccentHex = "#1B2838" }
        };
    }

    public async Task<List<WingetAppItem>> SearchWingetCatalogAsync(string query)
    {
        var list = new List<WingetAppItem>();
        if (string.IsNullOrWhiteSpace(query)) return list;

        var curatedMap = GetCuratedStoreCatalog().ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);

        var (_, output) = await DriverService.RunProcessAsync("winget.exe", $"search \"{query.Replace("\"", "")}\" --accept-source-agreements", null);
        var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        bool passedHeader = false;
        foreach (var raw in lines)
        {
            if (raw.StartsWith("---")) { passedHeader = true; continue; }
            if (!passedHeader) continue;

            var parts = System.Text.RegularExpressions.Regex.Split(raw.Trim(), @"\s{2,}");
            if (parts.Length >= 2)
            {
                var name = parts[0].Trim();
                var id = parts[1].Trim();
                if (id.Contains(' ') || id.Length < 3) continue;

                if (curatedMap.TryGetValue(id, out var curated))
                {
                    list.Add(new WingetAppItem
                    {
                        Id = curated.Id,
                        Name = curated.Name,
                        Category = "Busca WinGet",
                        Description = parts.Length >= 3 ? $"Versão: {parts[2].Trim()} • {curated.Description}" : curated.Description,
                        IconUrl = curated.IconUrl,
                        FallbackBadge = curated.FallbackBadge,
                        AccentHex = curated.AccentHex
                    });
                }
                else
                {
                    var inferredDomain = InferDomainFromWingetId(id);
                    list.Add(new WingetAppItem
                    {
                        Id = id,
                        Name = name,
                        Category = "Busca WinGet",
                        Description = parts.Length >= 3 ? $"Versão: {parts[2].Trim()} • ID: {id}" : $"ID: {id}",
                        IconUrl = !string.IsNullOrEmpty(inferredDomain)
                            ? $"https://www.google.com/s2/favicons?domain={inferredDomain}&sz=128"
                            : "",
                        FallbackBadge = name.Length >= 3 ? name[..3].ToUpperInvariant() : "APP",
                        AccentHex = "#0EA5E9"
                    });
                }
                if (list.Count >= 30) break;
            }
        }
        return list;
    }

    private static string InferDomainFromWingetId(string id)
    {
        var parts = id.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "";
        var pub = parts[0].ToLowerInvariant();
        var app = parts.Length > 1 ? parts[1].ToLowerInvariant() : pub;

        return pub switch
        {
            "microsoft" => "microsoft.com",
            "google" => "google.com",
            "mozilla" => "mozilla.org",
            "adobe" => "adobe.com",
            "jetbrains" => "jetbrains.com",
            "valve" => "store.steampowered.com",
            "videolan" => "videolan.org",
            "telegram" => "telegram.org",
            "notion" => "notion.so",
            "discord" => "discord.com",
            "spotify" => "spotify.com",
            "whatsapp" => "whatsapp.com",
            "zoom" => "zoom.us",
            "github" => "github.com",
            "git" => "git-scm.com",
            "python" => "python.org",
            "openjs" => "nodejs.org",
            "docker" => "docker.com",
            "epicgames" => "epicgames.com",
            "nvidia" => "nvidia.com",
            "amd" => "amd.com",
            "intel" => "intel.com",
            "opera" => "opera.com",
            "brave" => "brave.com",
            "vivaldi" => "vivaldi.com",
            "blenderfoundation" => "blender.org",
            "gimp" => "gimp.org",
            "inkscape" => "inkscape.org",
            "audacity" => "audacityteam.org",
            "obsproject" => "obsproject.com",
            "canonical" => "ubuntu.com",
            "oracle" => "oracle.com",
            "winscp" => "winscp.net",
            "filezilla" => "filezilla-project.org",
            "putty" => "putty.org",
            "teamviewer" => "teamviewer.com",
            "anydesksoftwaregmbh" => "anydesk.com",
            "rustdesk" => "rustdesk.com",
            _ => System.Text.RegularExpressions.Regex.IsMatch(pub, @"^[a-z0-9-]{3,}$") ? $"{pub}.com" : ""
        };
    }

    public async Task<List<WingetAppItem>> CheckWingetUpgradesAsync()
    {
        var list = new List<WingetAppItem>();
        var (_, output) = await DriverService.RunProcessAsync("winget.exe", "upgrade --accept-source-agreements", null);
        var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        bool passedHeader = false;
        foreach (var raw in lines)
        {
            if (raw.StartsWith("---")) { passedHeader = true; continue; }
            if (!passedHeader || raw.Contains("upgrades available") || raw.Contains("atualizações disponíveis")) continue;

            var parts = System.Text.RegularExpressions.Regex.Split(raw.Trim(), @"\s{2,}");
            if (parts.Length >= 4)
            {
                var id = parts[1].Trim();
                if (id.Contains(' ') || id.Length < 3) continue;
                list.Add(new WingetAppItem
                {
                    Name = parts[0].Trim(),
                    Id = id,
                    Category = "Atualização",
                    InstalledVersion = parts[2].Trim(),
                    AvailableVersion = parts[3].Trim(),
                    Description = $"Instalado: {parts[2].Trim()} → Nova: {parts[3].Trim()}",
                    FallbackBadge = "UPD",
                    AccentHex = "#10B981",
                    IsSelected = true
                });
            }
        }
        return list;
    }

    public async Task InstallAppsInMassAsync(IEnumerable<WingetAppItem> apps, IProgress<string>? progress, CancellationToken ct)
    {
        var selected = apps.Where(a => a.IsSelected).ToList();
        int idx = 0;
        foreach (var app in selected)
        {
            ct.ThrowIfCancellationRequested();
            idx++;
            progress?.Report($"[{idx}/{selected.Count}] Instalando {app.Name} ({app.Id})...");
            var (ok, _) = await DriverService.RunProcessAsync(
                "winget.exe",
                $"install --id \"{app.Id}\" -e --silent --accept-package-agreements --accept-source-agreements",
                progress,
                ct);
            progress?.Report(ok ? $"✔ {app.Name} instalado com sucesso." : $"⚠ {app.Name} finalizou com aviso (pode já estar atualizado).");
        }
        progress?.Report("Instalação em massa concluída!");
    }

    public async Task UpgradeAllAppsAsync(IProgress<string>? progress, CancellationToken ct)
    {
        progress?.Report("Executando atualização em massa via WinGet...");
        await DriverService.RunProcessAsync("winget.exe", "upgrade --all --silent --accept-package-agreements --accept-source-agreements", progress, ct);
        progress?.Report("Atualização de programas concluída!");
    }

    public string GenerateMassInstallerScript(IEnumerable<WingetAppItem> apps)
    {
        var selected = apps.Where(a => a.IsSelected).ToList();
        var sb = new StringBuilder();
        sb.AppendLine("@echo off");
        sb.AppendLine("title Nyshimura Diag - Instalador em Massa (WinGet)");
        sb.AppendLine("echo =====================================================");
        sb.AppendLine("echo   NYSHIMURA DIAG - INSTALADOR EM MASSA DE BANCADA");
        sb.AppendLine("echo =====================================================");
        sb.AppendLine("echo.");
        foreach (var app in selected)
        {
            sb.AppendLine($"echo Instalando {app.Name}...");
            sb.AppendLine($"winget install --id \"{app.Id}\" -e --silent --accept-package-agreements --accept-source-agreements");
        }
        sb.AppendLine("echo.");
        sb.AppendLine("echo Todos os programas selecionados foram processados!");
        sb.AppendLine("pause");
        return sb.ToString();
    }
}
