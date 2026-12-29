using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Management;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NyshimuraDiag.Core.Models;

namespace NyshimuraDiag.Core.Services;

public sealed class DiagnosticsAndRecoveryService
{
    public Task<(List<EventLogIssue> Issues, List<string> Minidumps)> ScanSystemErrorsAsync()
    {
        return Task.Run(() =>
        {
            var issues = new List<EventLogIssue>();
            try
            {
                var query = new EventLogQuery("System", PathType.LogName, "*[System[(Level=1 or Level=2)]]")
                {
                    ReverseDirection = true
                };
                using var reader = new EventLogReader(query);
                int count = 0;
                while (count < 40)
                {
                    using var rec = reader.ReadEvent();
                    if (rec == null) break;
                    string msg = "";
                    try { msg = rec.FormatDescription() ?? ""; } catch { }
                    if (msg.Length > 180) msg = msg[..180] + "...";

                    issues.Add(new EventLogIssue
                    {
                        TimeCreated = rec.TimeCreated ?? DateTime.MinValue,
                        Source = rec.ProviderName ?? "System",
                        Level = rec.Level == 1 ? "Crítico" : "Erro",
                        EventId = rec.Id,
                        Message = msg.Replace("\r", " ").Replace("\n", " ")
                    });
                    count++;
                }
            }
            catch { }

            var dumps = new List<string>();
            try
            {
                var dumpDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Minidump");
                if (Directory.Exists(dumpDir))
                {
                    dumps.AddRange(Directory.GetFiles(dumpDir, "*.dmp")
                        .OrderByDescending(File.GetLastWriteTime)
                        .Select(f => $"{Path.GetFileName(f)} ({File.GetLastWriteTime(f):dd/MM/yyyy HH:mm})"));
                }
            }
            catch { }

            return (issues, dumps);
        });
    }

    public async Task<string> RunPingDiagnosticAsync(string host = "8.8.8.8", int count = 6)
    {
        using var ping = new Ping();
        var times = new List<long>();
        int lost = 0;
        for (int i = 0; i < count; i++)
        {
            try
            {
                var reply = await ping.SendPingAsync(host, 2000);
                if (reply.Status == IPStatus.Success)
                    times.Add(reply.RoundtripTime);
                else
                    lost++;
            }
            catch { lost++; }
            await Task.Delay(200);
        }

        if (times.Count == 0)
            return $"Sem resposta de {host} (100% perda de pacotes).";

        double avg = times.Average();
        long min = times.Min();
        long max = times.Max();
        double jitter = max - min;
        return $"Host: {host} | Média: {avg:F1} ms | Mín/Máx: {min}/{max} ms | Jitter: {jitter:F0} ms | Perda: {lost}/{count}";
    }

    public Task<string> GetWindowsOemProductKeyAsync()
    {
        return Task.Run(() =>
        {
            try
            {
                using var searcher = new ManagementObjectSearcher("SELECT OA3xOriginalProductKey FROM SoftwareLicensingService");
                foreach (ManagementObject obj in searcher.Get())
                {
                    var key = obj["OA3xOriginalProductKey"]?.ToString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(key))
                        return key;
                }
            }
            catch { }
            return "Nenhuma chave OEM gravada na placa-mãe (ou licença digital vinculada à conta Microsoft).";
        });
    }

    public async Task<List<WifiProfileItem>> GetSavedWifiProfilesAsync()
    {
        var list = new List<WifiProfileItem>();
        var tempDir = Path.Combine(Path.GetTempPath(), $"nyshimura_wifi_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            // Native XML export works identically in PT-BR, EN-US, ES, etc. without console accent/codepage bugs!
            await DriverService.RunProcessAsync("netsh.exe", $"wlan export profile key=clear folder=\"{tempDir}\"", null);

            foreach (var xmlFile in Directory.GetFiles(tempDir, "*.xml"))
            {
                try
                {
                    var doc = System.Xml.Linq.XDocument.Load(xmlFile);
                    var ns = doc.Root?.GetDefaultNamespace() ?? System.Xml.Linq.XNamespace.None;
                    var ssid = doc.Descendants(ns + "SSID").Descendants(ns + "name").FirstOrDefault()?.Value
                               ?? doc.Descendants(ns + "name").FirstOrDefault()?.Value
                               ?? Path.GetFileNameWithoutExtension(xmlFile);
                    var auth = doc.Descendants(ns + "authentication").FirstOrDefault()?.Value ?? "WPA2/WPA3";
                    var key = doc.Descendants(ns + "keyMaterial").FirstOrDefault()?.Value;

                    list.Add(new WifiProfileItem
                    {
                        Ssid = ssid.Trim(),
                        Authentication = auth.Trim(),
                        Password = string.IsNullOrWhiteSpace(key) ? "(Rede aberta ou sem senha salva)" : key.Trim()
                    });
                }
                catch { }
            }
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }

        return list.OrderBy(w => w.Ssid, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public Task<List<LocalUserAccountItem>> GetLocalUserAccountsAsync()
    {
        return Task.Run(() =>
        {
            var list = new List<LocalUserAccountItem>();
            try
            {
                using var searcher = new ManagementObjectSearcher("SELECT Name, FullName, Disabled, Lockout FROM Win32_UserAccount WHERE LocalAccount = True");
                foreach (ManagementObject obj in searcher.Get())
                {
                    list.Add(new LocalUserAccountItem
                    {
                        Name = obj["Name"]?.ToString() ?? "",
                        FullName = obj["FullName"]?.ToString() ?? "",
                        Enabled = !(obj["Disabled"] is bool d && d),
                        Lockout = obj["Lockout"] is bool l && l
                    });
                }
            }
            catch { }
            return list;
        });
    }

    public Task<(bool Success, string Output)> ResetLocalAccountPasswordAsync(string username, string newPassword, IProgress<string>? progress)
    {
        var safeUser = username.Replace("\"", "");
        var safePass = newPassword.Replace("\"", "");
        return DriverService.RunProcessAsync("net.exe", $"user \"{safeUser}\" \"{safePass}\"", progress);
    }

    public Task<(bool Success, string Output)> ToggleLocalAccountAsync(string username, bool enable, IProgress<string>? progress)
    {
        var safeUser = username.Replace("\"", "");
        return DriverService.RunProcessAsync("net.exe", $"user \"{safeUser}\" /active:{(enable ? "yes" : "no")}", progress);
    }

    public async Task RunRepairCommandAsync(string commandKey, IProgress<string>? progress, CancellationToken ct)
    {
        switch (commandKey)
        {
            case "SFC":
                progress?.Report("Executando Verificador de Arquivos do Sistema (sfc /scannow)...");
                await DriverService.RunProcessAsync("sfc.exe", "/scannow", progress, ct);
                break;
            case "DISM":
                progress?.Report("Executando reparo de imagem do Windows (DISM /RestoreHealth)...");
                await DriverService.RunProcessAsync("dism.exe", "/Online /Cleanup-Image /RestoreHealth", progress, ct);
                break;
            case "NETRESET":
                progress?.Report("Resetando DNS, IP e Winsock...");
                await DriverService.RunProcessAsync("ipconfig.exe", "/flushdns", progress, ct);
                await DriverService.RunProcessAsync("netsh.exe", "winsock reset", progress, ct);
                await DriverService.RunProcessAsync("netsh.exe", "int ip reset", progress, ct);
                progress?.Report("Reset de rede concluído!");
                break;
            case "CLEANUP":
                progress?.Report("Limpando arquivos temporários do usuário e do Windows...");
                await Task.Run(() =>
                {
                    int deleted = 0;
                    foreach (var dir in new[] { Path.GetTempPath(), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp") })
                    {
                        if (!Directory.Exists(dir)) continue;
                        foreach (var file in Directory.GetFiles(dir))
                        {
                            try { File.Delete(file); deleted++; } catch { }
                        }
                    }
                    progress?.Report($"Limpeza concluída: {deleted} arquivos temporários removidos.");
                }, ct);
                break;
            case "BATTERYREPORT":
                var reportPath = Path.Combine(Path.GetTempPath(), "nyshimura_battery_report.html");
                await DriverService.RunProcessAsync("powercfg.exe", $"/batteryreport /output \"{reportPath}\"", progress, ct);
                if (File.Exists(reportPath))
                    Process.Start(new ProcessStartInfo(reportPath) { UseShellExecute = true });
                break;
        }
    }

    public void LaunchSystemTool(string exe, string args = "")
    {
        try
        {
            Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true });
        }
        catch { }
    }
}
