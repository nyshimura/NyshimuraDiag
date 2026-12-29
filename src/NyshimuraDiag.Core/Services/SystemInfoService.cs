using System.Management;
using System.Net.NetworkInformation;
using Hardware.Info;
using NyshimuraDiag.Core.Models;

namespace NyshimuraDiag.Core.Services;

public sealed class SystemInfoService
{
    private readonly HardwareBrandService _brandService;
    private readonly HardwareMonitorService _monitorService;

    public SystemInfoService(HardwareBrandService brandService, HardwareMonitorService monitorService)
    {
        _brandService = brandService;
        _monitorService = monitorService;
    }

    public Task<SystemOverviewModel> CollectOverviewAsync() => Task.Run(CollectOverview);

    public SystemOverviewModel CollectOverview()
    {
        var model = new SystemOverviewModel
        {
            MachineName = Environment.MachineName,
            UserName = Environment.UserName,
            Uptime = TimeSpan.FromMilliseconds(Environment.TickCount64)
        };

        var hw = new HardwareInfo();
        try
        {
            hw.RefreshOperatingSystem();
            hw.RefreshCPUList();
            hw.RefreshVideoControllerList();
            hw.RefreshMotherboardList();
            hw.RefreshBIOSList();
            hw.RefreshMemoryStatus();
            hw.RefreshMemoryList();
            hw.RefreshBatteryList();
        }
        catch { }

        // OS
        model.OsName = string.IsNullOrWhiteSpace(hw.OperatingSystem?.Name)
            ? $"Windows ({Environment.OSVersion.Version})"
            : hw.OperatingSystem.Name.Trim();
        model.OsVersion = hw.OperatingSystem?.VersionString ?? Environment.OSVersion.VersionString;
        model.OsArchitecture = Environment.Is64BitOperatingSystem ? "64-bit (x64)" : "32-bit (x86)";

        // CPU
        var cpu = hw.CpuList.FirstOrDefault();
        if (cpu != null)
        {
            model.CpuName = cpu.Name.Trim();
            model.CpuCores = (int)cpu.NumberOfCores;
            model.CpuThreads = (int)cpu.NumberOfLogicalProcessors;
            model.CpuMaxClockMhz = cpu.MaxClockSpeed;
            model.CpuBrand = _brandService.IdentifyCpu(cpu.Name);
        }

        // GPUs
        foreach (var gpu in hw.VideoControllerList)
        {
            var vramGb = gpu.AdapterRAM > 0 ? Math.Round(gpu.AdapterRAM / 1073741824.0, 1) : 0;
            model.Gpus.Add(new GpuSummaryItem
            {
                Name = gpu.Name.Trim(),
                VramGb = vramGb,
                DriverVersion = gpu.DriverVersion,
                Resolution = gpu.CurrentHorizontalResolution > 0
                    ? $"{gpu.CurrentHorizontalResolution}×{gpu.CurrentVerticalResolution} @ {gpu.CurrentRefreshRate}Hz"
                    : "N/D",
                Brand = _brandService.IdentifyGpu(gpu.Name)
            });
        }

        // Motherboard & BIOS
        var mb = hw.MotherboardList.FirstOrDefault();
        if (mb != null)
        {
            model.MotherboardManufacturer = mb.Manufacturer.Trim();
            model.MotherboardModel = mb.Product.Trim();
            model.MotherboardSerial = mb.SerialNumber?.Trim() ?? "";
            model.MotherboardBrand = _brandService.IdentifyMotherboardOrOem(mb.Manufacturer, mb.Product);
        }
        var bios = hw.BiosList.FirstOrDefault();
        if (bios != null)
        {
            model.BiosVersion = bios.Version.Trim();
            model.BiosDate = bios.ReleaseDate;
        }

        // RAM
        model.TotalRamGb = Math.Round(hw.MemoryStatus.TotalPhysical / 1073741824.0, 1);
        model.AvailableRamGb = Math.Round(hw.MemoryStatus.AvailablePhysical / 1073741824.0, 1);
        model.UsedMemorySlots = hw.MemoryList.Count;
        model.TotalMemorySlots = QueryTotalMemorySlots(hw.MemoryList.Count);
        foreach (var ram in hw.MemoryList)
        {
            model.RamModules.Add(new RamModuleItem
            {
                BankLabel = ram.BankLabel,
                DeviceLocator = ram.FormFactor.ToString(),
                CapacityGb = Math.Round(ram.Capacity / 1073741824.0, 1),
                SpeedMhz = ram.Speed,
                Manufacturer = ram.Manufacturer.Trim(),
                PartNumber = ram.PartNumber.Trim(),
                SerialNumber = ram.SerialNumber?.Trim() ?? "",
                MemoryType = ram.Speed >= 4400 ? "DDR5" : ram.Speed >= 2000 ? "DDR4" : "DDR3",
                Brand = _brandService.IdentifyRam(ram.Manufacturer)
            });
        }

        // Storage (WMI MSFT_PhysicalDisk + Win32_DiskDrive + LibreHardwareMonitor sensors)
        model.StorageDrives = CollectStorageDrives();

        // Battery
        model.Battery = CollectBatteryInfo(hw.BatteryList.FirstOrDefault());
        model.IsLaptop = model.Battery != null || IsLaptopChassis();

        // Network & Peripherals (for Anti-Tamper Before/After Audit)
        model.NetworkAdapters = CollectNetworkAdapters();
        model.Peripherals = CollectPeripherals(hw);

        // Compute quick health score & alerts
        ComputeHealthScore(model);
        return model;
    }

    private List<StorageDriveItem> CollectStorageDrives()
    {
        var drives = new List<StorageDriveItem>();
        var telemetry = _monitorService.LatestSnapshot;

        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage",
                "SELECT DeviceId, FriendlyName, SerialNumber, MediaType, BusType, Size, HealthStatus FROM MSFT_PhysicalDisk");
            foreach (ManagementObject obj in searcher.Get())
            {
                var name = obj["FriendlyName"]?.ToString()?.Trim() ?? "Disco";
                var busType = Convert.ToInt32(obj["BusType"] ?? 0);
                var mediaCode = Convert.ToInt32(obj["MediaType"] ?? 0);
                var mediaType = busType == 17 ? "NVMe SSD"
                    : mediaCode == 4 ? "SSD"
                    : mediaCode == 3 ? "HDD"
                    : name.Contains("NVMe", StringComparison.OrdinalIgnoreCase) ? "NVMe SSD" : "SSD";

                var sizeBytes = Convert.ToUInt64(obj["Size"] ?? 0UL);
                var healthCode = Convert.ToInt32(obj["HealthStatus"] ?? 0);
                var status = healthCode == 0 ? "Saudável" : healthCode == 1 ? "Atenção" : "Crítico";

                var item = new StorageDriveItem
                {
                    Index = int.TryParse(obj["DeviceId"]?.ToString(), out var idx) ? idx : drives.Count,
                    Model = name,
                    SerialNumber = obj["SerialNumber"]?.ToString()?.Trim() ?? "",
                    InterfaceType = busType switch { 17 => "NVMe", 11 => "SATA", 7 => "USB", 8 => "RAID", _ => "SATA/PCIe" },
                    MediaType = mediaType,
                    SizeGb = Math.Round(sizeBytes / 1073741824.0, 1),
                    Status = status,
                    Brand = _brandService.IdentifyStorage(name, mediaType)
                };

                // Enrich with LibreHardwareMonitor storage sensors (Temp, Remaining Life, Data Written)
                var sensorGroup = telemetry.Groups.FirstOrDefault(g =>
                    g.HardwareType == "Storage" &&
                    (g.Name.Contains(name, StringComparison.OrdinalIgnoreCase) || name.Contains(g.Name, StringComparison.OrdinalIgnoreCase)));

                if (sensorGroup != null)
                {
                    item.TemperatureC = sensorGroup.Sensors.FirstOrDefault(s => s.SensorType == "Temperature")?.Value;
                    var life = sensorGroup.Sensors.FirstOrDefault(s =>
                        s.SensorType == "Level" &&
                        (s.Name.Contains("Life", StringComparison.OrdinalIgnoreCase) || s.Name.Contains("Remaining", StringComparison.OrdinalIgnoreCase)))?.Value;
                    if (life.HasValue) item.HealthPercent = (int)Math.Clamp(life.Value, 0, 100);

                    var written = sensorGroup.Sensors.FirstOrDefault(s =>
                        s.SensorType == "Data" && s.Name.Contains("Written", StringComparison.OrdinalIgnoreCase))?.Value;
                    if (written.HasValue) item.DataWrittenTb = Math.Round(written.Value / 1024.0, 2);

                    foreach (var s in sensorGroup.Sensors)
                    {
                        item.SmartAttributes.Add(new SmartAttributeItem
                        {
                            Id = s.SensorType,
                            Name = s.Name,
                            Value = s.FormattedValue,
                            Status = s.IsCritical ? "Crítico" : s.IsWarning ? "Atenção" : "OK"
                        });
                    }
                }

                item.HealthPercent ??= status == "Saudável" ? 100 : status == "Atenção" ? 60 : 25;
                drives.Add(item);
            }
        }
        catch
        {
            // Fallback to Win32_DiskDrive
            try
            {
                using var fallback = new ManagementObjectSearcher("SELECT Index, Model, SerialNumber, InterfaceType, Size, Status FROM Win32_DiskDrive");
                foreach (ManagementObject obj in fallback.Get())
                {
                    var name = obj["Model"]?.ToString()?.Trim() ?? "Disco";
                    drives.Add(new StorageDriveItem
                    {
                        Index = Convert.ToInt32(obj["Index"] ?? 0),
                        Model = name,
                        SerialNumber = obj["SerialNumber"]?.ToString()?.Trim() ?? "",
                        InterfaceType = obj["InterfaceType"]?.ToString() ?? "SATA",
                        MediaType = name.Contains("NVMe", StringComparison.OrdinalIgnoreCase) ? "NVMe SSD" : "SSD/HDD",
                        SizeGb = Math.Round(Convert.ToUInt64(obj["Size"] ?? 0UL) / 1073741824.0, 1),
                        Status = obj["Status"]?.ToString() ?? "OK",
                        HealthPercent = 100,
                        Brand = _brandService.IdentifyStorage(name)
                    });
                }
            }
            catch { }
        }

        return drives;
    }

    private BatterySummaryItem? CollectBatteryInfo(Battery? hwBat)
    {
        if (hwBat == null) return null;
        var item = new BatterySummaryItem
        {
            Name = "Bateria Principal",
            ChargePercent = hwBat.EstimatedChargeRemaining,
            Status = hwBat.BatteryStatusDescription,
            DesignCapacityMwh = hwBat.DesignCapacity,
            FullChargeCapacityMwh = hwBat.FullChargeCapacity
        };

        // Enrich with root\wmi accurate mWh values
        try
        {
            using var s1 = new ManagementObjectSearcher(@"root\wmi", "SELECT DesignedCapacity FROM BatteryStaticData");
            foreach (ManagementObject o in s1.Get())
                item.DesignCapacityMwh = Convert.ToDouble(o["DesignedCapacity"] ?? item.DesignCapacityMwh);

            using var s2 = new ManagementObjectSearcher(@"root\wmi", "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity");
            foreach (ManagementObject o in s2.Get())
                item.FullChargeCapacityMwh = Convert.ToDouble(o["FullChargedCapacity"] ?? item.FullChargeCapacityMwh);
        }
        catch { }

        return item;
    }

    private List<NetworkAdapterSummary> CollectNetworkAdapters()
    {
        var list = new List<NetworkAdapterSummary>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                    continue;

                var ip = nic.GetIPProperties().UnicastAddresses
                    .FirstOrDefault(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)?
                    .Address.ToString() ?? "Sem IP";

                var speedMbps = nic.Speed > 0 ? nic.Speed / 1_000_000 : 0;
                list.Add(new NetworkAdapterSummary
                {
                    Name = nic.Description,
                    IpAddress = ip,
                    MacAddress = nic.GetPhysicalAddress().ToString(),
                    SpeedLabel = speedMbps >= 1000 ? $"{speedMbps / 1000.0:F1} Gbps" : $"{speedMbps} Mbps",
                    IsUp = nic.OperationalStatus == OperationalStatus.Up,
                    Brand = _brandService.IdentifyHardwareGeneric("network", nic.Description)
                });
            }
        }
        catch { }
        return list.OrderByDescending(n => n.IsUp).ToList();
    }

    private static List<PeripheralDeviceItem> CollectPeripherals(HardwareInfo hw)
    {
        var list = new List<PeripheralDeviceItem>();
        try
        {
            hw.RefreshMonitorList();
            hw.RefreshSoundDeviceList();
            hw.RefreshKeyboardList();
            hw.RefreshMouseList();

            foreach (var m in hw.MonitorList)
                list.Add(new PeripheralDeviceItem { Category = "Monitor / Tela", Name = m.Name?.Trim() ?? m.Caption?.Trim() ?? "Monitor", Manufacturer = m.MonitorManufacturer?.Trim() ?? "" });
            foreach (var s in hw.SoundDeviceList)
                list.Add(new PeripheralDeviceItem { Category = "Áudio / Som", Name = s.Name?.Trim() ?? "Dispositivo de Áudio", Manufacturer = s.Manufacturer?.Trim() ?? "" });
            foreach (var k in hw.KeyboardList)
                list.Add(new PeripheralDeviceItem { Category = "Teclado", Name = k.Description?.Trim() ?? k.Name?.Trim() ?? "Teclado", Manufacturer = "" });
            foreach (var ms in hw.MouseList)
                list.Add(new PeripheralDeviceItem { Category = "Mouse / Touchpad", Name = ms.Description?.Trim() ?? ms.Name?.Trim() ?? "Mouse", Manufacturer = ms.Manufacturer?.Trim() ?? "" });

            using var camSearcher = new ManagementObjectSearcher("SELECT Name, Manufacturer, PNPDeviceID FROM Win32_PnPEntity WHERE PNPClass = 'Camera' OR PNPClass = 'Image'");
            foreach (ManagementObject obj in camSearcher.Get())
            {
                var n = obj["Name"]?.ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(n))
                    list.Add(new PeripheralDeviceItem { Category = "Webcam / Câmera", Name = n, Manufacturer = obj["Manufacturer"]?.ToString()?.Trim() ?? "", DeviceId = obj["PNPDeviceID"]?.ToString() ?? "" });
            }
        }
        catch { }
        return list;
    }

    private static int QueryTotalMemorySlots(int fallback)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT MemoryDevices FROM Win32_PhysicalMemoryArray");
            int total = 0;
            foreach (ManagementObject obj in searcher.Get())
                total += Convert.ToInt32(obj["MemoryDevices"] ?? 0);
            return total > 0 ? total : fallback;
        }
        catch { return fallback; }
    }

    private static bool IsLaptopChassis()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT ChassisTypes FROM Win32_SystemEnclosure");
            foreach (ManagementObject obj in searcher.Get())
            {
                if (obj["ChassisTypes"] is ushort[] types && types.Any(t => t is 8 or 9 or 10 or 11 or 14 or 30 or 31 or 32))
                    return true;
            }
        }
        catch { }
        return false;
    }

    private void ComputeHealthScore(SystemOverviewModel model)
    {
        int score = 100;
        var alerts = new List<HealthAlertItem>();

        foreach (var drive in model.StorageDrives)
        {
            if (drive.HealthPercent < 60 || drive.Status == "Crítico")
            {
                score -= 25;
                alerts.Add(new HealthAlertItem
                {
                    Severity = "Critical",
                    Title = $"Disco em risco: {drive.Model}",
                    Description = $"Saúde reportada em {drive.HealthPercent}% ({drive.Status}). Recomenda-se backup imediato e substituição."
                });
            }
            else if (drive.MediaType == "HDD")
            {
                score -= 10;
                alerts.Add(new HealthAlertItem
                {
                    Severity = "Warning",
                    Title = $"HDD Mecânico detectado: {drive.Model}",
                    Description = "A troca por SSD/NVMe pode multiplicar o desempenho geral do sistema."
                });
            }
        }

        if (model.TotalRamGb < 8)
        {
            score -= 15;
            alerts.Add(new HealthAlertItem
            {
                Severity = "Warning",
                Title = $"Memória RAM limitada ({model.TotalRamGb} GB)",
                Description = "Windows 10/11 opera com gargalo abaixo de 8 GB. Upgrade recomendado."
            });
        }

        if (model.Battery != null && model.Battery.WearLevelPercent >= 40)
        {
            score -= 15;
            alerts.Add(new HealthAlertItem
            {
                Severity = "Warning",
                Title = $"Desgaste elevado na bateria ({model.Battery.WearLevelPercent:F0}%)",
                Description = $"Capacidade atual de {model.Battery.FullChargeCapacityMwh:F0} mWh vs {model.Battery.DesignCapacityMwh:F0} mWh original."
            });
        }

        var snap = _monitorService.LatestSnapshot;
        if (snap.CpuTempC >= 85f)
        {
            score -= 20;
            alerts.Add(new HealthAlertItem
            {
                Severity = "Critical",
                Title = $"Temperatura alta na CPU ({snap.CpuTempC:F1}°C)",
                Description = "Possível ressecamento de pasta térmica ou obstrução do cooler."
            });
        }

        if (alerts.Count == 0)
        {
            alerts.Add(new HealthAlertItem
            {
                Severity = "Info",
                Title = "Nenhum problema crítico detectado na triagem inicial",
                Description = "Execute os testes de estresse e verificação de drivers para validação completa de bancada."
            });
        }

        model.HealthScore = Math.Clamp(score, 10, 100);
        model.HealthStatusLabel = model.HealthScore >= 85 ? "Excelente" : model.HealthScore >= 65 ? "Atenção" : "Crítico";
        model.Alerts = alerts;
    }
}
