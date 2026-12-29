using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using LibreHardwareMonitor.Hardware;
using NyshimuraDiag.Core.Models;

namespace NyshimuraDiag.Core.Services;

/// <summary>
/// 100% Native Windows + LibreHardwareMonitor telemetry engine.
/// Reads CPU load/temp, Integrated & Dedicated GPUs (Intel Iris Xe/UHD, AMD Radeon, NVIDIA),
/// RAM usage, Storage SMART temps/wear, and Battery without requiring external kernel drivers.
/// </summary>
public sealed class HardwareMonitorService : IDisposable
{
    private readonly HardwareBrandService _brandService;
    private readonly Computer _computer;
    private readonly object _lock = new();
    private readonly Dictionary<string, (float Min, float Max)> _minMaxCache = new();
    private PerformanceCounter? _cpuLoadCounter;
    private List<PerformanceCounter>? _gpu3dCounters;
    private bool _isOpen;
    private string? _cachedCpuName;
    private List<(string Name, double VramGb)>? _cachedGpus;

    public LiveTelemetrySnapshot LatestSnapshot { get; private set; } = new();

    public HardwareMonitorService(HardwareBrandService brandService)
    {
        _brandService = brandService;
        _computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMemoryEnabled = true,
            IsMotherboardEnabled = true,
            IsControllerEnabled = true,
            IsStorageEnabled = true,
            IsNetworkEnabled = true,
            IsBatteryEnabled = true
        };
        try
        {
            _cpuLoadCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
            _ = _cpuLoadCounter.NextValue();
        }
        catch { }

        InitNativeGpuCounters();
    }

    private void InitNativeGpuCounters()
    {
        try
        {
            if (!PerformanceCounterCategory.Exists("GPU Engine")) return;
            var cat = new PerformanceCounterCategory("GPU Engine");
            var instances = cat.GetInstanceNames()
                .Where(n => n.Contains("engtype_3D", StringComparison.OrdinalIgnoreCase))
                .Take(32)
                .ToList();
            _gpu3dCounters = new List<PerformanceCounter>();
            foreach (var inst in instances)
            {
                try
                {
                    var c = new PerformanceCounter("GPU Engine", "Utilization Percentage", inst);
                    _ = c.NextValue();
                    _gpu3dCounters.Add(c);
                }
                catch { }
            }
        }
        catch { _gpu3dCounters = null; }
    }

    public void Start()
    {
        lock (_lock)
        {
            if (_isOpen) return;
            try
            {
                _computer.Open();
                _isOpen = true;
            }
            catch { _isOpen = false; }
        }
    }

    public LiveTelemetrySnapshot Poll()
    {
        lock (_lock)
        {
            if (!_isOpen) Start();

            var snapshot = new LiveTelemetrySnapshot { Timestamp = DateTime.Now };
            float? cpuTemp = null, cpuLoad = null, cpuPower = null;
            float? gpuTemp = null, gpuHotspot = null, gpuLoad = null;
            float? ramLoad = null, maxStorageTemp = null;

            if (_isOpen)
            {
                foreach (var hw in _computer.Hardware)
                {
                    try
                    {
                        hw.Update();
                        var group = new SensorHardwareGroup
                        {
                            HardwareId = hw.Identifier.ToString(),
                            Name = hw.Name,
                            HardwareType = hw.HardwareType.ToString(),
                            Brand = _brandService.IdentifyHardwareGeneric(hw.HardwareType.ToString(), hw.Name)
                        };

                        CollectSensors(hw, group.Sensors);
                        foreach (var sub in hw.SubHardware)
                        {
                            sub.Update();
                            CollectSensors(sub, group.Sensors);
                        }

                        if (hw.HardwareType == HardwareType.Cpu)
                        {
                            _cachedCpuName ??= hw.Name;
                            cpuTemp ??= FindSensorValue(group.Sensors, "Temperature", "Package", "Tctl", "Tdie", "Core Average", "CPU");
                            cpuLoad ??= FindSensorValue(group.Sensors, "Load", "CPU Total");
                            cpuPower ??= FindSensorValue(group.Sensors, "Power", "Package", "CPU");
                        }
                        else if (hw.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
                        {
                            var t = FindSensorValue(group.Sensors, "Temperature", "GPU Core", "Core", "VR");
                            if (t.HasValue && (!gpuTemp.HasValue || t > gpuTemp)) gpuTemp = t;
                            var hs = FindSensorValue(group.Sensors, "Temperature", "Hot Spot", "Hotspot");
                            if (hs.HasValue) gpuHotspot = hs;
                            var ld = FindSensorValue(group.Sensors, "Load", "GPU Core", "D3D 3D");
                            if (ld.HasValue && (!gpuLoad.HasValue || ld > gpuLoad)) gpuLoad = ld;
                        }
                        else if (hw.HardwareType == HardwareType.Memory)
                        {
                            ramLoad ??= FindSensorValue(group.Sensors, "Load", "Memory");
                        }
                        else if (hw.HardwareType == HardwareType.Storage)
                        {
                            var st = FindSensorValue(group.Sensors, "Temperature", "Temperature", "Composite");
                            if (st.HasValue && (!maxStorageTemp.HasValue || st > maxStorageTemp))
                                maxStorageTemp = st;
                        }

                        if (group.Sensors.Count > 0)
                            snapshot.Groups.Add(group);
                    }
                    catch { }
                }
            }

            // Native Windows Fallbacks for CPU, NVIDIA, Integrated/Any GPU (Intel Iris Xe/UHD, AMD), RAM & Storage
            EnrichCpuFallback(snapshot, ref cpuTemp, ref cpuLoad);
            EnrichNvidiaSmiFallback(snapshot, ref gpuTemp, ref gpuLoad);
            EnrichNativeGpuFallback(snapshot, ref gpuTemp, ref gpuLoad, cpuTemp);
            EnrichRamFallback(snapshot, ref ramLoad);
            EnrichStorageFallback(snapshot, ref maxStorageTemp);

            snapshot.CpuTempC = cpuTemp;
            snapshot.CpuLoadPercent = cpuLoad;
            snapshot.CpuPowerWatts = cpuPower;
            snapshot.GpuTempC = gpuTemp;
            snapshot.GpuHotspotC = gpuHotspot;
            snapshot.GpuLoadPercent = gpuLoad;
            snapshot.RamLoadPercent = ramLoad;
            snapshot.MaxStorageTempC = maxStorageTemp;

            LatestSnapshot = snapshot;
            return snapshot;
        }
    }

    private void EnrichCpuFallback(LiveTelemetrySnapshot snapshot, ref float? cpuTemp, ref float? cpuLoad)
    {
        if (!cpuLoad.HasValue)
        {
            try
            {
                var val = _cpuLoadCounter?.NextValue();
                if (val.HasValue) cpuLoad = Math.Clamp(val.Value, 0, 100);
            }
            catch { }
        }

        if (!cpuTemp.HasValue)
            cpuTemp = QueryAcpiThermalZoneC();

        var cpuGroup = snapshot.Groups.FirstOrDefault(g => g.HardwareType == "Cpu");
        if (cpuGroup == null && (cpuTemp.HasValue || cpuLoad.HasValue))
        {
            var cpuName = _cachedCpuName ?? QueryWmiCpuName();
            cpuGroup = new SensorHardwareGroup
            {
                HardwareId = "native-cpu",
                Name = cpuName,
                HardwareType = "Cpu",
                Brand = _brandService.IdentifyCpu(cpuName)
            };
            snapshot.Groups.Insert(0, cpuGroup);
        }

        if (cpuGroup != null)
        {
            if (cpuTemp.HasValue && !cpuGroup.Sensors.Any(s => s.SensorType == "Temperature"))
                cpuGroup.Sensors.Insert(0, MakeTrackedSensor("cpu-acpi-temp", cpuGroup.Name, "Temperatura do Processador", "Temperature", cpuTemp.Value, "°C"));
            if (cpuLoad.HasValue && !cpuGroup.Sensors.Any(s => s.SensorType == "Load"))
                cpuGroup.Sensors.Add(MakeTrackedSensor("cpu-native-load", cpuGroup.Name, "Uso Total da CPU", "Load", cpuLoad.Value, "%"));
        }
    }

    private void EnrichNativeGpuFallback(LiveTelemetrySnapshot snapshot, ref float? gpuTemp, ref float? gpuLoad, float? cpuTemp)
    {
        if (snapshot.Groups.Any(g => g.HardwareType.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase)))
            return;

        _cachedGpus ??= QueryWmiGpus();
        if (_cachedGpus.Count == 0) return;

        // Read native Windows 10/11 GPU 3D utilization across active engines
        float nativeLoad = 0;
        if (_gpu3dCounters is { Count: > 0 })
        {
            foreach (var c in _gpu3dCounters)
            {
                try { nativeLoad += c.NextValue(); } catch { }
            }
            nativeLoad = Math.Clamp(nativeLoad, 0, 100);
        }

        // Read native Windows GPU shared/dedicated memory usage
        float? gpuMemUsedGb = QueryNativeGpuMemoryUsedGb();

        foreach (var (name, vramGb) in _cachedGpus)
        {
            var brand = _brandService.IdentifyGpu(name);
            var grp = new SensorHardwareGroup
            {
                HardwareId = $"native-gpu-{name}",
                Name = name,
                HardwareType = brand.BrandName == "Intel" ? "GpuIntel" : brand.BrandName == "AMD" ? "GpuAmd" : "GpuNvidia",
                Brand = brand
            };

            gpuLoad ??= nativeLoad;
            grp.Sensors.Add(MakeTrackedSensor($"gpu-load-{name}", name, "Uso GPU 3D (DirectX)", "Load", nativeLoad, "%"));

            if (gpuMemUsedGb.HasValue)
                grp.Sensors.Add(MakeTrackedSensor($"gpu-mem-{name}", name, "Memória de Vídeo em Uso", "Data", gpuMemUsedGb.Value, "GB"));
            if (vramGb > 0)
                grp.Sensors.Add(MakeTrackedSensor($"gpu-vram-{name}", name, "VRAM Dedicada", "Data", (float)vramGb, "GB"));

            // Integrated Intel/AMD GPU shares die temperature with CPU package
            bool isIntegrated = name.Contains("Iris", StringComparison.OrdinalIgnoreCase)
                || name.Contains("UHD", StringComparison.OrdinalIgnoreCase)
                || name.Contains("HD Graphics", StringComparison.OrdinalIgnoreCase)
                || name.Contains("Radeon(TM) Graphics", StringComparison.OrdinalIgnoreCase);

            if (isIntegrated && cpuTemp.HasValue)
            {
                gpuTemp ??= cpuTemp.Value;
                grp.Sensors.Insert(0, MakeTrackedSensor($"gpu-igpu-temp-{name}", name, "Temperatura GPU Integrada (Die)", "Temperature", cpuTemp.Value, "°C"));
            }

            snapshot.Groups.Add(grp);
        }
    }

    private static List<(string Name, double VramGb)> QueryWmiGpus()
    {
        var list = new List<(string, double)>();
        try
        {
            using var s = new ManagementObjectSearcher("SELECT Name, AdapterRAM FROM Win32_VideoController");
            foreach (ManagementObject o in s.Get())
            {
                var n = o["Name"]?.ToString()?.Trim();
                if (string.IsNullOrWhiteSpace(n)) continue;
                double vram = Math.Round(Convert.ToUInt64(o["AdapterRAM"] ?? 0UL) / 1073741824.0, 1);
                list.Add((n, vram));
            }
        }
        catch { }
        return list;
    }

    private static float? QueryNativeGpuMemoryUsedGb()
    {
        try
        {
            if (!PerformanceCounterCategory.Exists("GPU Adapter Memory")) return null;
            var cat = new PerformanceCounterCategory("GPU Adapter Memory");
            double totalBytes = 0;
            foreach (var inst in cat.GetInstanceNames().Take(4))
            {
                try
                {
                    using var c1 = new PerformanceCounter("GPU Adapter Memory", "Dedicated Usage", inst);
                    using var c2 = new PerformanceCounter("GPU Adapter Memory", "Shared Usage", inst);
                    totalBytes += c1.NextValue() + c2.NextValue();
                }
                catch { }
            }
            return totalBytes > 0 ? (float)(totalBytes / 1073741824.0) : null;
        }
        catch { return null; }
    }

    private void EnrichNvidiaSmiFallback(LiveTelemetrySnapshot snapshot, ref float? gpuTemp, ref float? gpuLoad)
    {
        if (gpuTemp.HasValue && gpuLoad.HasValue) return;
        try
        {
            var smiPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "nvidia-smi.exe");
            if (!File.Exists(smiPath))
                smiPath = @"C:\Program Files\NVIDIA Corporation\NVSMI\nvidia-smi.exe";
            if (!File.Exists(smiPath)) return;

            var psi = new ProcessStartInfo
            {
                FileName = smiPath,
                Arguments = "--query-gpu=name,temperature.gpu,utilization.gpu,memory.used,memory.total,fan.speed,power.draw,clocks.gr --format=csv,noheader,nounits",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return;
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(1500);

            foreach (var line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var cols = line.Split(',').Select(c => c.Trim()).ToArray();
                if (cols.Length < 8) continue;

                string name = cols[0];
                var grp = snapshot.Groups.FirstOrDefault(g => g.HardwareType.StartsWith("Gpu", StringComparison.OrdinalIgnoreCase) && g.Name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase));
                if (grp == null)
                {
                    grp = new SensorHardwareGroup
                    {
                        HardwareId = $"nvml-{name}",
                        Name = name,
                        HardwareType = "GpuNvidia",
                        Brand = _brandService.IdentifyGpu(name)
                    };
                    snapshot.Groups.Add(grp);
                }

                if (TryParseFloat(cols[1], out var t))
                {
                    gpuTemp ??= t;
                    if (!grp.Sensors.Any(s => s.SensorType == "Temperature"))
                        grp.Sensors.Add(MakeTrackedSensor($"nv-temp-{name}", name, "GPU Core", "Temperature", t, "°C"));
                }
                if (TryParseFloat(cols[2], out var ld))
                {
                    gpuLoad ??= ld;
                    if (!grp.Sensors.Any(s => s.SensorType == "Load"))
                        grp.Sensors.Add(MakeTrackedSensor($"nv-load-{name}", name, "GPU Core Load", "Load", ld, "%"));
                }
                if (TryParseFloat(cols[3], out var memUsed) && TryParseFloat(cols[4], out var memTot) && memTot > 0)
                {
                    if (!grp.Sensors.Any(s => s.Name.Contains("VRAM")))
                        grp.Sensors.Add(MakeTrackedSensor($"nv-vram-{name}", name, $"VRAM Usada (de {memTot / 1024f:F1} GB)", "Data", memUsed / 1024f, "GB"));
                }
                if (TryParseFloat(cols[5], out var fan))
                {
                    if (!grp.Sensors.Any(s => s.SensorType == "Control"))
                        grp.Sensors.Add(MakeTrackedSensor($"nv-fan-{name}", name, "Ventoinha GPU", "Control", fan, "%"));
                }
                if (TryParseFloat(cols[6], out var pwr))
                {
                    if (!grp.Sensors.Any(s => s.SensorType == "Power"))
                        grp.Sensors.Add(MakeTrackedSensor($"nv-pwr-{name}", name, "Consumo GPU", "Power", pwr, "W"));
                }
                if (TryParseFloat(cols[7], out var clk))
                {
                    if (!grp.Sensors.Any(s => s.SensorType == "Clock"))
                        grp.Sensors.Add(MakeTrackedSensor($"nv-clk-{name}", name, "Clock GPU", "Clock", clk, "MHz"));
                }
            }
        }
        catch { }
    }

    private void EnrichRamFallback(LiveTelemetrySnapshot snapshot, ref float? ramLoad)
    {
        if (ramLoad.HasValue) return;
        try
        {
            var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (GlobalMemoryStatusEx(ref mem))
            {
                ramLoad = mem.dwMemoryLoad;
                float usedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / 1073741824f;
                float availGb = mem.ullAvailPhys / 1073741824f;

                var grp = snapshot.Groups.FirstOrDefault(g => g.HardwareType == "Memory");
                if (grp == null)
                {
                    grp = new SensorHardwareGroup
                    {
                        HardwareId = "native-ram",
                        Name = "Memória RAM do Sistema",
                        HardwareType = "Memory",
                        Brand = _brandService.IdentifyRam("RAM")
                    };
                    snapshot.Groups.Add(grp);
                }
                if (!grp.Sensors.Any(s => s.SensorType == "Load"))
                {
                    grp.Sensors.Add(MakeTrackedSensor("ram-load", grp.Name, "Uso de Memória", "Load", ramLoad.Value, "%"));
                    grp.Sensors.Add(MakeTrackedSensor("ram-used", grp.Name, "Memória em Uso", "Data", usedGb, "GB"));
                    grp.Sensors.Add(MakeTrackedSensor("ram-free", grp.Name, "Memória Disponível", "Data", availGb, "GB"));
                }
            }
        }
        catch { }
    }

    private void EnrichStorageFallback(LiveTelemetrySnapshot snapshot, ref float? maxStorageTemp)
    {
        if (maxStorageTemp.HasValue) return;
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage",
                "SELECT DeviceId, Temperature, Wear, PowerOnHours FROM MSFT_StorageReliabilityCounter");
            foreach (ManagementObject obj in searcher.Get())
            {
                var tempObj = obj["Temperature"];
                if (tempObj == null) continue;
                float t = Convert.ToSingle(tempObj);
                if (t is > 5f and < 110f)
                {
                    if (!maxStorageTemp.HasValue || t > maxStorageTemp) maxStorageTemp = t;
                    string devId = obj["DeviceId"]?.ToString() ?? "0";
                    if (!snapshot.Groups.Any(g => g.HardwareType == "Storage" && g.Sensors.Any(s => s.SensorType == "Temperature")))
                    {
                        var grp = new SensorHardwareGroup
                        {
                            HardwareId = $"wmi-disk-{devId}",
                            Name = $"Unidade de Armazenamento #{devId}",
                            HardwareType = "Storage",
                            Brand = _brandService.IdentifyStorage("SSD")
                        };
                        grp.Sensors.Add(MakeTrackedSensor($"disk-temp-{devId}", grp.Name, "Temperatura do Disco", "Temperature", t, "°C"));
                        if (obj["Wear"] != null)
                        {
                            float wear = Convert.ToSingle(obj["Wear"]);
                            grp.Sensors.Add(MakeTrackedSensor($"disk-life-{devId}", grp.Name, "Vida Útil Restante", "Level", Math.Clamp(100f - wear, 0, 100), "%"));
                        }
                        snapshot.Groups.Add(grp);
                    }
                }
            }
        }
        catch { }
    }

    private static float? QueryAcpiThermalZoneC()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
            float? best = null;
            foreach (ManagementObject obj in searcher.Get())
            {
                double raw = Convert.ToDouble(obj["CurrentTemperature"] ?? 0);
                float c = (float)((raw - 2732.0) / 10.0);
                if (c is > 15f and < 115f && (!best.HasValue || c > best))
                    best = c;
            }
            if (best.HasValue) return best;
        }
        catch { }

        try
        {
            using var s2 = new ManagementObjectSearcher("SELECT Temperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation");
            foreach (ManagementObject obj in s2.Get())
            {
                float c = Convert.ToSingle(obj["Temperature"] ?? 0) - 273.15f;
                if (c is > 15f and < 115f) return c;
            }
        }
        catch { }
        return null;
    }

    private string QueryWmiCpuName()
    {
        try
        {
            using var s = new ManagementObjectSearcher("SELECT Name FROM Win32_Processor");
            foreach (ManagementObject o in s.Get())
            {
                var n = o["Name"]?.ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(n)) { _cachedCpuName = n; return n; }
            }
        }
        catch { }
        return "Processador";
    }

    private SensorReadingItem MakeTrackedSensor(string id, string hwName, string name, string type, float val, string unit)
    {
        if (!_minMaxCache.TryGetValue(id, out var mm))
            mm = (val, val);
        else
            mm = (Math.Min(mm.Min, val), Math.Max(mm.Max, val));
        _minMaxCache[id] = mm;

        return new SensorReadingItem
        {
            Id = id,
            HardwareName = hwName,
            Name = name,
            SensorType = type,
            Value = val,
            Min = mm.Min,
            Max = mm.Max,
            Unit = unit
        };
    }

    private static bool TryParseFloat(string s, out float val) =>
        float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out val);

    private static void CollectSensors(IHardware hw, List<SensorReadingItem> target)
    {
        foreach (var s in hw.Sensors)
        {
            if (s.SensorType is not (SensorType.Temperature or SensorType.Load or SensorType.Clock
                or SensorType.Fan or SensorType.Voltage or SensorType.Power or SensorType.Data
                or SensorType.Level or SensorType.Control))
                continue;
            if (!s.Value.HasValue) continue;

            target.Add(new SensorReadingItem
            {
                Id = s.Identifier.ToString(),
                HardwareName = hw.Name,
                Name = s.Name,
                SensorType = s.SensorType.ToString(),
                Value = s.Value,
                Min = s.Min,
                Max = s.Max,
                Unit = GetUnit(s.SensorType)
            });
        }
    }

    private static float? FindSensorValue(List<SensorReadingItem> sensors, string type, params string[] preferredNames)
    {
        foreach (var pref in preferredNames)
        {
            var match = sensors.FirstOrDefault(x =>
                x.SensorType == type &&
                x.Value.HasValue &&
                x.Name.Contains(pref, StringComparison.OrdinalIgnoreCase));
            if (match != null) return match.Value;
        }
        return sensors.FirstOrDefault(x => x.SensorType == type && x.Value.HasValue)?.Value;
    }

    private static string GetUnit(SensorType type) => type switch
    {
        SensorType.Temperature => "°C",
        SensorType.Load => "%",
        SensorType.Control => "%",
        SensorType.Level => "%",
        SensorType.Clock => "MHz",
        SensorType.Fan => "RPM",
        SensorType.Voltage => "V",
        SensorType.Power => "W",
        SensorType.Data => "GB",
        _ => ""
    };

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    public void Dispose()
    {
        lock (_lock)
        {
            _cpuLoadCounter?.Dispose();
            if (_gpu3dCounters != null)
            {
                foreach (var c in _gpu3dCounters)
                    try { c.Dispose(); } catch { }
            }
            if (!_isOpen) return;
            try { _computer.Close(); } catch { }
            _isOpen = false;
        }
    }
}
