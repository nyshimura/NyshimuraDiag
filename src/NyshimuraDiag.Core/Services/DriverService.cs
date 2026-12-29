using System.Diagnostics;
using System.Management;
using NyshimuraDiag.Core.Models;

namespace NyshimuraDiag.Core.Services;

public sealed class DriverService
{
    private readonly HardwareBrandService _brandService;

    public DriverService(HardwareBrandService brandService)
    {
        _brandService = brandService;
    }

    public Task<List<DriverItem>> ScanInstalledDriversAsync() => Task.Run(ScanInstalledDrivers);

    public List<DriverItem> ScanInstalledDrivers()
    {
        var errorMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var entitySearcher = new ManagementObjectSearcher("SELECT DeviceID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode != 0");
            foreach (ManagementObject obj in entitySearcher.Get())
            {
                var id = obj["DeviceID"]?.ToString();
                if (!string.IsNullOrWhiteSpace(id))
                    errorMap[id] = Convert.ToInt32(obj["ConfigManagerErrorCode"] ?? 0);
            }
        }
        catch { }

        var list = new List<DriverItem>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT DeviceName, DeviceClass, Manufacturer, DriverVersion, DriverDate, InfName, DeviceID, IsSigned FROM Win32_PnPSignedDriver");
            foreach (ManagementObject obj in searcher.Get())
            {
                var name = obj["DeviceName"]?.ToString()?.Trim();
                if (string.IsNullOrWhiteSpace(name)) continue;

                var deviceId = obj["DeviceID"]?.ToString() ?? "";
                var mfg = obj["Manufacturer"]?.ToString()?.Trim() ?? "";
                var rawDate = obj["DriverDate"]?.ToString() ?? "";
                var formattedDate = rawDate.Length >= 8
                    ? $"{rawDate[6..8]}/{rawDate[4..6]}/{rawDate[..4]}"
                    : rawDate;

                errorMap.TryGetValue(deviceId, out var errCode);

                var devClass = obj["DeviceClass"]?.ToString() ?? "Outro";
                var brand = ClassifyDriverIcon(devClass, mfg, name, errCode);

                list.Add(new DriverItem
                {
                    DeviceName = name,
                    DeviceClass = devClass,
                    Manufacturer = mfg,
                    DriverVersion = obj["DriverVersion"]?.ToString() ?? "",
                    DriverDate = formattedDate,
                    InfName = obj["InfName"]?.ToString() ?? "",
                    HardwareId = deviceId,
                    IsSigned = obj["IsSigned"] is bool b && b,
                    ErrorCode = errCode,
                    Brand = brand
                });
            }
        }
        catch { }

        // Add problem devices that didn't even have a signed driver entry
        foreach (var kv in errorMap)
        {
            if (list.Any(d => d.HardwareId.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)))
                continue;

            list.Add(new DriverItem
            {
                DeviceName = $"Dispositivo sem driver ({kv.Key})",
                DeviceClass = "Desconhecido",
                Manufacturer = "Não instalado",
                HardwareId = kv.Key,
                ErrorCode = kv.Value,
                Brand = new HardwareBrandInfo { BrandName = "Alerta", ShortTag = "ERR", PrimaryHex = "#EF4444", SecondaryHex = "#991B1B" }
            });
        }

        return list
            .OrderByDescending(d => d.HasProblem)
            .ThenBy(d => d.DeviceClass)
            .ThenBy(d => d.DeviceName)
            .ToList();
    }

    private HardwareBrandInfo ClassifyDriverIcon(string devClass, string mfg, string name, int errCode)
    {
        if (errCode != 0)
            return new() { Key = BrandKey.ErrorDevice, BrandName = "Atenção", FamilyBadge = "Erro", PrimaryHex = "#DC2626", SecondaryHex = "#991B1B", TopLabel = "ERRO", ShortTag = "!" };

        var cls = devClass.ToUpperInvariant();
        var full = $"{mfg} {name}".ToUpperInvariant();

        if (cls == "DISPLAY")
            return _brandService.IdentifyGpu(name);

        if (cls == "BLUETOOTH" || full.Contains("BLUETOOTH"))
            return new() { Key = BrandKey.Bluetooth, BrandName = "Bluetooth", FamilyBadge = "Bluetooth", PrimaryHex = "#2563EB", SecondaryHex = "#1D4ED8", TopLabel = "BT", ShortTag = "BT" };

        if (cls == "CAMERA" || cls == "IMAGE" || full.Contains("CAMERA") || full.Contains("WEBCAM"))
            return new() { Key = BrandKey.Camera, BrandName = "Câmera", FamilyBadge = "Webcam", PrimaryHex = "#7C3AED", SecondaryHex = "#5B21B6", TopLabel = "CAM", ShortTag = "CAM" };

        if (cls == "MEDIA" || cls == "AUDIOENDPOINT" || full.Contains("AUDIO") || full.Contains("SOUND") || full.Contains("REALTEK") && full.Contains("AUDIO"))
            return new() { Key = BrandKey.Audio, BrandName = "Áudio", FamilyBadge = "Som", PrimaryHex = "#0D9488", SecondaryHex = "#0F766E", TopLabel = "SOM", ShortTag = "ÁUDIO" };

        if (cls == "NET" || full.Contains("WI-FI") || full.Contains("WIFI") || full.Contains("WIRELESS") || full.Contains("WLAN"))
        {
            if (full.Contains("WI-FI") || full.Contains("WIFI") || full.Contains("WIRELESS") || full.Contains("WLAN") || full.Contains("AX200") || full.Contains("AX201") || full.Contains("AX210") || full.Contains("AX211"))
                return new() { Key = BrandKey.Wifi, BrandName = "Wi-Fi", FamilyBadge = "Rede Sem Fio", PrimaryHex = "#0284C7", SecondaryHex = "#0369A1", TopLabel = "WI-FI", ShortTag = "WI-FI" };
            return new() { Key = BrandKey.Ethernet, BrandName = "Rede", FamilyBadge = "Ethernet", PrimaryHex = "#0891B2", SecondaryHex = "#155E75", TopLabel = "LAN", ShortTag = "REDE" };
        }

        if (cls is "DISKDRIVE" or "SCSIADAPTER" or "HDC")
            return _brandService.IdentifyStorage(name);

        return _brandService.IdentifyMotherboardOrOem(mfg, name);
    }

    public async Task<(bool Success, string Output)> ExportDriverBackupAsync(string targetFolder, IProgress<string>? progress)
    {
        Directory.CreateDirectory(targetFolder);
        progress?.Report($"Exportando todos os drivers instalados para: {targetFolder}");
        return await RunProcessAsync("pnputil.exe", $"/export-driver * \"{targetFolder}\"", progress);
    }

    public async Task<(bool Success, string Output)> CreateRestorePointAsync(string description, IProgress<string>? progress)
    {
        progress?.Report("Criando Ponto de Restauração do Windows...");
        var cmd = $"Checkpoint-Computer -Description '{description.Replace("'", "")}' -RestorePointType 'MODIFY_SETTINGS'";
        return await RunProcessAsync("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -Command \"{cmd}\"", progress);
    }

    public Task<List<WindowsUpdateItem>> SearchDriverUpdatesAsync(IProgress<string>? progress)
    {
        return Task.Run(() =>
        {
            var results = new List<WindowsUpdateItem>();
            progress?.Report("Consultando Microsoft Update Catalog (WUApi) por drivers WHQL mais atuais...");
            try
            {
                var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
                if (sessionType == null) return results;

                dynamic session = Activator.CreateInstance(sessionType)!;
                dynamic searcher = session.CreateUpdateSearcher();
                dynamic searchResult = searcher.Search("IsInstalled=0 and Type='Driver'");

                int count = searchResult.Updates.Count;
                for (int i = 0; i < count; i++)
                {
                    dynamic u = searchResult.Updates.Item(i);
                    string title = u.Title?.ToString() ?? "Driver Update";
                    double sizeMb = 0;
                    try { sizeMb = Math.Round((double)u.MaxDownloadSize / (1024.0 * 1024.0), 1); } catch { }

                    results.Add(new WindowsUpdateItem
                    {
                        Id = u.Identity?.UpdateID?.ToString() ?? Guid.NewGuid().ToString(),
                        Title = title,
                        Category = "Driver WHQL",
                        IsDriver = true,
                        SizeMb = sizeMb,
                        IsSelected = true,
                        Status = "Disponível",
                        DriverManufacturer = TryGetDynamicString(() => u.DriverManufacturer),
                        DriverVersion = TryGetDynamicString(() => u.DriverVerDate)
                    });
                }
                progress?.Report($"Busca concluída: {results.Count} atualização(ões) de driver encontradas.");
            }
            catch (Exception ex)
            {
                progress?.Report($"Aviso WUApi Drivers: {ex.Message}");
            }
            return results;
        });
    }

    private static string TryGetDynamicString(Func<object?> getter)
    {
        try { return getter()?.ToString() ?? ""; } catch { return ""; }
    }

    public static async Task<(bool Success, string Output)> RunProcessAsync(string fileName, string arguments, IProgress<string>? progress, CancellationToken ct = default)
    {
        var sb = new System.Text.StringBuilder();
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var proc = new Process { StartInfo = psi };
        proc.OutputDataReceived += (_, e) =>
        {
            if (e.Data != null)
            {
                sb.AppendLine(e.Data);
                progress?.Report(e.Data);
            }
        };
        proc.ErrorDataReceived += (_, e) =>
        {
            if (e.Data != null)
            {
                sb.AppendLine(e.Data);
                progress?.Report(e.Data);
            }
        };

        proc.Start();
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        await proc.WaitForExitAsync(ct);
        return (proc.ExitCode == 0, sb.ToString());
    }
}
