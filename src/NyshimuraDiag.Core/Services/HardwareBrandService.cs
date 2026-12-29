using NyshimuraDiag.Core.Models;

namespace NyshimuraDiag.Core.Services;

public sealed class HardwareBrandService
{
    private static string Logo(string domain) => $"https://www.google.com/s2/favicons?domain={domain}&sz=128";

    public HardwareBrandInfo IdentifyCpu(string? name)
    {
        var s = (name ?? "").ToUpperInvariant();
        if (s.Contains("INTEL"))
        {
            if (s.Contains("CORE") && s.Contains("ULTRA"))
                return new() { Key = BrandKey.IntelCoreUltra, BrandName = "Intel", FamilyBadge = "Core Ultra", PrimaryHex = "#0068B5", SecondaryHex = "#00C7FD", ShortTag = "INTEL ULTRA", LogoUrl = Logo("intel.com") };
            if (s.Contains("XEON"))
                return new() { Key = BrandKey.IntelXeon, BrandName = "Intel", FamilyBadge = "Xeon", PrimaryHex = "#004B87", SecondaryHex = "#00AEEF", ShortTag = "XEON", LogoUrl = Logo("intel.com") };
            if (s.Contains("CORE"))
            {
                var tier = s.Contains("I9") ? "Core i9" : s.Contains("I7") ? "Core i7" : s.Contains("I5") ? "Core i5" : s.Contains("I3") ? "Core i3" : "Core";
                return new() { Key = BrandKey.IntelCore, BrandName = "Intel", FamilyBadge = tier, PrimaryHex = "#0071C5", SecondaryHex = "#00AEEF", ShortTag = tier.ToUpperInvariant(), LogoUrl = Logo("intel.com") };
            }
            return new() { Key = BrandKey.Intel, BrandName = "Intel", FamilyBadge = "Intel", PrimaryHex = "#0071C5", SecondaryHex = "#00AEEF", ShortTag = "INTEL", LogoUrl = Logo("intel.com") };
        }
        if (s.Contains("AMD") || s.Contains("RYZEN") || s.Contains("ATHLON") || s.Contains("EPYC") || s.Contains("THREADRIPPER"))
        {
            if (s.Contains("THREADRIPPER"))
                return new() { Key = BrandKey.AmdThreadripper, BrandName = "AMD", FamilyBadge = "Threadripper", PrimaryHex = "#ED1C24", SecondaryHex = "#F26522", ShortTag = "TR", LogoUrl = Logo("amd.com") };
            if (s.Contains("RYZEN"))
            {
                var tier = s.Contains("RYZEN 9") ? "Ryzen 9" : s.Contains("RYZEN 7") ? "Ryzen 7" : s.Contains("RYZEN 5") ? "Ryzen 5" : s.Contains("RYZEN 3") ? "Ryzen 3" : "Ryzen";
                return new() { Key = BrandKey.AmdRyzen, BrandName = "AMD", FamilyBadge = tier, PrimaryHex = "#F26522", SecondaryHex = "#ED1C24", ShortTag = tier.ToUpperInvariant(), LogoUrl = Logo("amd.com") };
            }
            return new() { Key = BrandKey.Amd, BrandName = "AMD", FamilyBadge = "AMD", PrimaryHex = "#ED1C24", SecondaryHex = "#F26522", ShortTag = "AMD", LogoUrl = Logo("amd.com") };
        }
        if (s.Contains("QUALCOMM") || s.Contains("SNAPDRAGON"))
            return new() { Key = BrandKey.Qualcomm, BrandName = "Qualcomm", FamilyBadge = "Snapdragon", PrimaryHex = "#CC0000", SecondaryHex = "#E11D48", ShortTag = "SNAPDRAGON", LogoUrl = Logo("qualcomm.com") };

        return new() { Key = BrandKey.GenericCpu, BrandName = "CPU", FamilyBadge = "Processador", PrimaryHex = "#3B82F6", SecondaryHex = "#1D4ED8", ShortTag = "CPU" };
    }

    public HardwareBrandInfo IdentifyGpu(string? name)
    {
        var s = (name ?? "").ToUpperInvariant();
        if (s.Contains("NVIDIA") || s.Contains("GEFORCE") || s.Contains("RTX") || s.Contains("GTX") || s.Contains("QUADRO"))
        {
            var badge = s.Contains("RTX") ? "GeForce RTX" : s.Contains("GTX") ? "GeForce GTX" : s.Contains("QUADRO") ? "Quadro" : "NVIDIA";
            return new() { Key = s.Contains("RTX") ? BrandKey.NvidiaRtx : BrandKey.Nvidia, BrandName = "NVIDIA", FamilyBadge = badge, PrimaryHex = "#76B900", SecondaryHex = "#4D7C0F", ShortTag = s.Contains("RTX") ? "RTX" : "NVIDIA", LogoUrl = Logo("nvidia.com") };
        }
        if (s.Contains("AMD") || s.Contains("RADEON") || s.Contains("RX "))
            return new() { Key = BrandKey.AmdRadeon, BrandName = "AMD", FamilyBadge = "Radeon", PrimaryHex = "#ED1C24", SecondaryHex = "#991B1B", ShortTag = "RADEON", LogoUrl = Logo("amd.com") };
        if (s.Contains("INTEL") || s.Contains("ARC") || s.Contains("IRIS") || s.Contains("UHD"))
        {
            var badge = s.Contains("ARC") ? "Intel Arc" : s.Contains("IRIS") ? "Iris Xe" : "Intel UHD";
            return new() { Key = BrandKey.IntelArc, BrandName = "Intel", FamilyBadge = badge, PrimaryHex = "#0068B5", SecondaryHex = "#0EA5E9", ShortTag = s.Contains("ARC") ? "ARC" : "IRIS XE", LogoUrl = Logo("intel.com") };
        }
        return new() { Key = BrandKey.GenericGpu, BrandName = "GPU", FamilyBadge = "Gráficos", PrimaryHex = "#8B5CF6", SecondaryHex = "#6D28D9", ShortTag = "GPU" };
    }

    public HardwareBrandInfo IdentifyStorage(string? model, string? mediaType = null)
    {
        var s = (model ?? "").ToUpperInvariant();
        if (s.Contains("SAMSUNG")) return new() { Key = BrandKey.Samsung, BrandName = "Samsung", FamilyBadge = mediaType ?? "SSD", PrimaryHex = "#1428A0", SecondaryHex = "#2563EB", ShortTag = "SAMSUNG", LogoUrl = Logo("samsung.com") };
        if (s.Contains("KINGSTON") || s.Contains("KC3000") || s.Contains("NV2") || s.Contains("A400")) return new() { Key = BrandKey.Kingston, BrandName = "Kingston", FamilyBadge = mediaType ?? "SSD", PrimaryHex = "#E11D48", SecondaryHex = "#9F1239", ShortTag = "KINGSTON", LogoUrl = Logo("kingston.com") };
        if (s.Contains("WDC") || s.Contains("WD ") || s.Contains("WD_") || s.Contains("WESTERN DIGITAL")) return new() { Key = BrandKey.WesternDigital, BrandName = "Western Digital", FamilyBadge = mediaType ?? "Storage", PrimaryHex = "#0067B3", SecondaryHex = "#0284C7", ShortTag = "WD", LogoUrl = Logo("westerndigital.com") };
        if (s.Contains("SEAGATE") || s.StartsWith("ST")) return new() { Key = BrandKey.Seagate, BrandName = "Seagate", FamilyBadge = mediaType ?? "Storage", PrimaryHex = "#6EBE49", SecondaryHex = "#15803D", ShortTag = "SEAGATE", LogoUrl = Logo("seagate.com") };
        if (s.Contains("CRUCIAL") || s.Contains("CT") || s.Contains("MICRON")) return new() { Key = BrandKey.Crucial, BrandName = "Crucial", FamilyBadge = mediaType ?? "SSD", PrimaryHex = "#0284C7", SecondaryHex = "#0369A1", ShortTag = "CRUCIAL", LogoUrl = Logo("crucial.com") };
        if (s.Contains("SANDISK")) return new() { Key = BrandKey.SanDisk, BrandName = "SanDisk", FamilyBadge = mediaType ?? "SSD", PrimaryHex = "#DC2626", SecondaryHex = "#991B1B", ShortTag = "SANDISK", LogoUrl = Logo("sandisk.com") };
        if (s.Contains("CORSAIR") || s.Contains("MP600") || s.Contains("MP700")) return new() { Key = BrandKey.Corsair, BrandName = "Corsair", FamilyBadge = mediaType ?? "SSD", PrimaryHex = "#EAB308", SecondaryHex = "#A16207", ShortTag = "CORSAIR", LogoUrl = Logo("corsair.com") };
        if (s.Contains("ADATA") || s.Contains("XPG")) return new() { Key = BrandKey.Adata, BrandName = "ADATA / XPG", FamilyBadge = mediaType ?? "SSD", PrimaryHex = "#0EA5E9", SecondaryHex = "#0369A1", ShortTag = "ADATA", LogoUrl = Logo("adata.com") };
        if (s.Contains("TOSHIBA") || s.Contains("KIOXIA")) return new() { Key = BrandKey.Toshiba, BrandName = "Kioxia / Toshiba", FamilyBadge = mediaType ?? "Storage", PrimaryHex = "#E11D48", SecondaryHex = "#BE123C", ShortTag = "KIOXIA", LogoUrl = Logo("kioxia.com") };

        var key = (mediaType ?? "").Contains("NVMe", StringComparison.OrdinalIgnoreCase)
            ? BrandKey.GenericNvme
            : (mediaType ?? "").Contains("HDD", StringComparison.OrdinalIgnoreCase)
                ? BrandKey.GenericHdd
                : BrandKey.GenericSsd;

        return new() { Key = key, BrandName = "Armazenamento", FamilyBadge = mediaType ?? "Disco", PrimaryHex = "#0D9488", SecondaryHex = "#115E59", ShortTag = (mediaType ?? "SSD").ToUpperInvariant() };
    }

    public HardwareBrandInfo IdentifyMotherboardOrOem(string? manufacturer, string? model = null)
    {
        var s = $"{manufacturer} {model}".ToUpperInvariant();
        if (s.Contains("ASUS") || s.Contains("ASUSTEK") || s.Contains("ROG")) return new() { Key = BrandKey.Asus, BrandName = "ASUS", FamilyBadge = s.Contains("ROG") ? "ROG" : "ASUS", PrimaryHex = "#00539B", SecondaryHex = "#1E40AF", ShortTag = "ASUS", LogoUrl = Logo("asus.com") };
        if (s.Contains("MSI") || s.Contains("MICRO-STAR")) return new() { Key = BrandKey.Msi, BrandName = "MSI", FamilyBadge = "MSI", PrimaryHex = "#DC2626", SecondaryHex = "#7F1D1D", ShortTag = "MSI", LogoUrl = Logo("msi.com") };
        if (s.Contains("GIGABYTE") || s.Contains("AORUS")) return new() { Key = BrandKey.Gigabyte, BrandName = "Gigabyte", FamilyBadge = s.Contains("AORUS") ? "AORUS" : "Gigabyte", PrimaryHex = "#EA580C", SecondaryHex = "#9A3412", ShortTag = "GIGABYTE", LogoUrl = Logo("gigabyte.com") };
        if (s.Contains("ASROCK")) return new() { Key = BrandKey.AsRock, BrandName = "ASRock", FamilyBadge = "ASRock", PrimaryHex = "#16A34A", SecondaryHex = "#166534", ShortTag = "ASROCK", LogoUrl = Logo("asrock.com") };
        if (s.Contains("DELL") || s.Contains("ALIENWARE")) return new() { Key = BrandKey.Dell, BrandName = "Dell", FamilyBadge = "Dell", PrimaryHex = "#007DB8", SecondaryHex = "#0369A1", ShortTag = "DELL", LogoUrl = Logo("dell.com") };
        if (s.Contains("LENOVO") || s.Contains("THINKPAD")) return new() { Key = BrandKey.Lenovo, BrandName = "Lenovo", FamilyBadge = "Lenovo", PrimaryHex = "#E2231A", SecondaryHex = "#991B1B", ShortTag = "LENOVO", LogoUrl = Logo("lenovo.com") };
        if (s.Contains("HP") || s.Contains("HEWLETT")) return new() { Key = BrandKey.Hp, BrandName = "HP", FamilyBadge = "HP", PrimaryHex = "#0096D6", SecondaryHex = "#0284C7", ShortTag = "HP", LogoUrl = Logo("hp.com") };
        if (s.Contains("ACER") || s.Contains("PREDATOR")) return new() { Key = BrandKey.Acer, BrandName = "Acer", FamilyBadge = "Acer", PrimaryHex = "#83B81A", SecondaryHex = "#4D7C0F", ShortTag = "ACER", LogoUrl = Logo("acer.com") };
        if (s.Contains("SAMSUNG")) return new() { Key = BrandKey.Samsung, BrandName = "Samsung", FamilyBadge = "Samsung", PrimaryHex = "#1428A0", SecondaryHex = "#1E3A8A", ShortTag = "SAMSUNG", LogoUrl = Logo("samsung.com") };
        return new() { Key = BrandKey.GenericMotherboard, BrandName = string.IsNullOrWhiteSpace(manufacturer) ? "Placa-Mãe" : manufacturer.Trim(), FamilyBadge = "MB", PrimaryHex = "#6366F1", SecondaryHex = "#4338CA", ShortTag = "MB" };
    }

    public HardwareBrandInfo IdentifyRam(string? manufacturer)
    {
        var s = (manufacturer ?? "").ToUpperInvariant();
        if (s.Contains("CORSAIR")) return new() { Key = BrandKey.Corsair, BrandName = "Corsair", FamilyBadge = "RAM", PrimaryHex = "#EAB308", SecondaryHex = "#A16207", ShortTag = "CORSAIR", LogoUrl = Logo("corsair.com") };
        if (s.Contains("KINGSTON") || s.Contains("HYPERX") || s.Contains("FURY")) return new() { Key = BrandKey.Kingston, BrandName = "Kingston", FamilyBadge = "RAM", PrimaryHex = "#E11D48", SecondaryHex = "#9F1239", ShortTag = "KINGSTON", LogoUrl = Logo("kingston.com") };
        if (s.Contains("SAMSUNG")) return new() { Key = BrandKey.Samsung, BrandName = "Samsung", FamilyBadge = "RAM", PrimaryHex = "#1428A0", SecondaryHex = "#1E40AF", ShortTag = "SAMSUNG", LogoUrl = Logo("samsung.com") };
        if (s.Contains("CRUCIAL") || s.Contains("MICRON")) return new() { Key = BrandKey.Crucial, BrandName = "Crucial / Micron", FamilyBadge = "RAM", PrimaryHex = "#0284C7", SecondaryHex = "#0369A1", ShortTag = "CRUCIAL", LogoUrl = Logo("crucial.com") };
        if (s.Contains("HYNIX")) return new() { Key = BrandKey.GenericRam, BrandName = "SK Hynix", FamilyBadge = "RAM", PrimaryHex = "#E11D48", SecondaryHex = "#EA580C", ShortTag = "SK HYNIX", LogoUrl = Logo("skhynix.com") };
        if (s.Contains("ADATA") || s.Contains("XPG")) return new() { Key = BrandKey.Adata, BrandName = "ADATA / XPG", FamilyBadge = "RAM", PrimaryHex = "#0EA5E9", SecondaryHex = "#0369A1", ShortTag = "ADATA", LogoUrl = Logo("adata.com") };
        return new() { Key = BrandKey.GenericRam, BrandName = string.IsNullOrWhiteSpace(manufacturer) ? "Memória RAM" : manufacturer.Trim(), FamilyBadge = "RAM", PrimaryHex = "#10B981", SecondaryHex = "#047857", ShortTag = "RAM" };
    }

    public HardwareBrandInfo IdentifyHardwareGeneric(string? hardwareType, string? name)
    {
        return (hardwareType ?? "").ToLowerInvariant() switch
        {
            "cpu" => IdentifyCpu(name),
            "gpunvidia" or "gpuamd" or "gpuintel" => IdentifyGpu(name),
            "storage" => IdentifyStorage(name),
            "motherboard" or "superio" => IdentifyMotherboardOrOem(name),
            "memory" => IdentifyRam(name),
            "battery" => new() { Key = BrandKey.GenericBattery, BrandName = "Bateria", FamilyBadge = "Energia", PrimaryHex = "#22C55E", SecondaryHex = "#15803D", ShortTag = "BAT" },
            "network" => (name ?? "").Contains("Realtek", StringComparison.OrdinalIgnoreCase)
                ? new() { Key = BrandKey.Realtek, BrandName = "Realtek", FamilyBadge = "Rede", PrimaryHex = "#0284C7", SecondaryHex = "#0369A1", ShortTag = "REALTEK" }
                : (name ?? "").Contains("Intel", StringComparison.OrdinalIgnoreCase)
                    ? new() { Key = BrandKey.Intel, BrandName = "Intel", FamilyBadge = "Rede", PrimaryHex = "#0071C5", SecondaryHex = "#0369A1", ShortTag = "INTEL" }
                    : new() { Key = BrandKey.GenericNetwork, BrandName = "Rede", FamilyBadge = "NIC", PrimaryHex = "#06B6D4", SecondaryHex = "#0E7490", ShortTag = "NIC" },
            _ => new() { Key = BrandKey.Unknown, BrandName = "Hardware", FamilyBadge = hardwareType ?? "Sensor", PrimaryHex = "#64748B", SecondaryHex = "#334155", ShortTag = "HW" }
        };
    }
}
