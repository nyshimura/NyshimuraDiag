namespace NyshimuraDiag.Core.Models;

public sealed class SensorHardwareGroup
{
    public string HardwareId { get; set; } = "";
    public string Name { get; set; } = "";
    public string HardwareType { get; set; } = "";
    public HardwareBrandInfo Brand { get; set; } = new();
    public List<SensorReadingItem> Sensors { get; set; } = new();
}

public sealed class SensorReadingItem
{
    public string Id { get; set; } = "";
    public string HardwareName { get; set; } = "";
    public string Name { get; set; } = "";
    public string SensorType { get; set; } = ""; // Temperature, Load, Clock, Fan, Voltage, Power, Data
    public float? Value { get; set; }
    public float? Min { get; set; }
    public float? Max { get; set; }
    public string Unit { get; set; } = "";
    public bool IsWarning => SensorType == "Temperature" && Value >= 80f;
    public bool IsCritical => SensorType == "Temperature" && Value >= 92f;

    public string FormattedValue => Value.HasValue ? $"{Value.Value:F1} {Unit}".Trim() : "--";
    public string FormattedMin => Min.HasValue ? $"{Min.Value:F1}" : "--";
    public string FormattedMax => Max.HasValue ? $"{Max.Value:F1}" : "--";
}

public sealed class LiveTelemetrySnapshot
{
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public float? CpuTempC { get; set; }
    public float? CpuLoadPercent { get; set; }
    public float? CpuPowerWatts { get; set; }
    public float? GpuTempC { get; set; }
    public float? GpuHotspotC { get; set; }
    public float? GpuLoadPercent { get; set; }
    public float? RamLoadPercent { get; set; }
    public float? MaxStorageTempC { get; set; }
    public List<SensorHardwareGroup> Groups { get; set; } = new();
}
