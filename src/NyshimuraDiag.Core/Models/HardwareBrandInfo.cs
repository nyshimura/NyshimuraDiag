namespace NyshimuraDiag.Core.Models;

public enum BrandKey
{
    Unknown,
    Intel,
    IntelCore,
    IntelCoreUltra,
    IntelXeon,
    IntelArc,
    Amd,
    AmdRyzen,
    AmdThreadripper,
    AmdRadeon,
    Nvidia,
    NvidiaRtx,
    Qualcomm,
    Samsung,
    Kingston,
    WesternDigital,
    Seagate,
    Crucial,
    SanDisk,
    Corsair,
    Adata,
    Toshiba,
    Asus,
    Msi,
    Gigabyte,
    AsRock,
    Dell,
    Lenovo,
    Hp,
    Acer,
    Realtek,
    Windows,
    GenericCpu,
    GenericGpu,
    GenericRam,
    GenericNvme,
    GenericSsd,
    GenericHdd,
    GenericMotherboard,
    GenericBattery,
    GenericNetwork,
    Wifi,
    Ethernet,
    Bluetooth,
    Audio,
    Camera,
    ErrorDevice
}

public sealed class HardwareBrandInfo
{
    public BrandKey Key { get; init; } = BrandKey.Unknown;
    public string BrandName { get; init; } = "Genérico";
    public string FamilyBadge { get; init; } = "";
    public string PrimaryHex { get; init; } = "#3B82F6";
    public string SecondaryHex { get; init; } = "#1D4ED8";
    public string ShortTag { get; init; } = "HW";
    public string TopLabel { get; init; } = "";
    public string LogoUrl { get; init; } = "";
}
