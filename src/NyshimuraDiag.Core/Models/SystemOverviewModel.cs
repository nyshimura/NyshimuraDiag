namespace NyshimuraDiag.Core.Models;

public sealed class SystemOverviewModel
{
    public string MachineName { get; set; } = Environment.MachineName;
    public string UserName { get; set; } = Environment.UserName;
    public string OsName { get; set; } = "Windows";
    public string OsVersion { get; set; } = "";
    public string OsArchitecture { get; set; } = "";
    public TimeSpan Uptime { get; set; }
    public bool IsLaptop { get; set; }

    public string CpuName { get; set; } = "Detectando...";
    public int CpuCores { get; set; }
    public int CpuThreads { get; set; }
    public uint CpuMaxClockMhz { get; set; }
    public HardwareBrandInfo CpuBrand { get; set; } = new();

    public List<GpuSummaryItem> Gpus { get; set; } = new();
    public string MotherboardManufacturer { get; set; } = "";
    public string MotherboardModel { get; set; } = "";
    public string MotherboardSerial { get; set; } = "";
    public string BiosVersion { get; set; } = "";
    public string BiosDate { get; set; } = "";
    public HardwareBrandInfo MotherboardBrand { get; set; } = new();

    public double TotalRamGb { get; set; }
    public double AvailableRamGb { get; set; }
    public int TotalMemorySlots { get; set; }
    public int UsedMemorySlots { get; set; }
    public List<RamModuleItem> RamModules { get; set; } = new();

    public List<StorageDriveItem> StorageDrives { get; set; } = new();
    public BatterySummaryItem? Battery { get; set; }
    public List<NetworkAdapterSummary> NetworkAdapters { get; set; } = new();
    public List<PeripheralDeviceItem> Peripherals { get; set; } = new();

    public int HealthScore { get; set; } = 100;
    public string HealthStatusLabel { get; set; } = "Saudável";
    public List<HealthAlertItem> Alerts { get; set; } = new();
}

public sealed class GpuSummaryItem
{
    public string Name { get; set; } = "";
    public double VramGb { get; set; }
    public string DriverVersion { get; set; } = "";
    public string Resolution { get; set; } = "";
    public HardwareBrandInfo Brand { get; set; } = new();
}

public sealed class RamModuleItem
{
    public string BankLabel { get; set; } = "";
    public string DeviceLocator { get; set; } = "";
    public double CapacityGb { get; set; }
    public uint SpeedMhz { get; set; }
    public string Manufacturer { get; set; } = "";
    public string PartNumber { get; set; } = "";
    public string SerialNumber { get; set; } = "";
    public string MemoryType { get; set; } = "DDR";
    public HardwareBrandInfo Brand { get; set; } = new();
}

public sealed class PeripheralDeviceItem
{
    public string Category { get; set; } = ""; // Monitor, Áudio, Teclado/Mouse, Câmera, USB
    public string Name { get; set; } = "";
    public string Manufacturer { get; set; } = "";
    public string DeviceId { get; set; } = "";
}

public sealed class StorageDriveItem
{
    public int Index { get; set; }
    public string Model { get; set; } = "";
    public string SerialNumber { get; set; } = "";
    public string InterfaceType { get; set; } = "";
    public string MediaType { get; set; } = "SSD"; // NVMe, SSD, HDD
    public double SizeGb { get; set; }
    public string Status { get; set; } = "OK";
    public int? HealthPercent { get; set; }
    public float? TemperatureC { get; set; }
    public int? PowerOnHours { get; set; }
    public double? DataWrittenTb { get; set; }
    public int? ReallocatedSectors { get; set; }
    public HardwareBrandInfo Brand { get; set; } = new();
    public List<SmartAttributeItem> SmartAttributes { get; set; } = new();
}

public sealed class SmartAttributeItem
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
    public string Status { get; set; } = "OK";
}

public sealed class BatterySummaryItem
{
    public string Name { get; set; } = "Bateria";
    public int ChargePercent { get; set; }
    public string Status { get; set; } = "";
    public double DesignCapacityMwh { get; set; }
    public double FullChargeCapacityMwh { get; set; }
    public double WearLevelPercent => DesignCapacityMwh > 0
        ? Math.Clamp((1.0 - (FullChargeCapacityMwh / DesignCapacityMwh)) * 100.0, 0, 100)
        : 0;
    public double HealthPercent => 100.0 - WearLevelPercent;
    public float? DischargeRateWatts { get; set; }
    public float? Voltage { get; set; }
}

public sealed class NetworkAdapterSummary
{
    public string Name { get; set; } = "";
    public string IpAddress { get; set; } = "";
    public string MacAddress { get; set; } = "";
    public string SpeedLabel { get; set; } = "";
    public bool IsUp { get; set; }
    public HardwareBrandInfo Brand { get; set; } = new();
}

public sealed class HealthAlertItem
{
    public string Severity { get; set; } = "Info"; // Critical, Warning, Info
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
}
