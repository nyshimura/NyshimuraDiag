using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using NyshimuraDiag.App.Services;
using NyshimuraDiag.Core.Models;
using NyshimuraDiag.Core.Services;

namespace NyshimuraDiag.App.Views;

public partial class OverviewPage : UserControl
{
    private readonly SystemInfoService _systemInfo;
    private readonly WorkbenchState _state;

    public OverviewPage()
    {
        InitializeComponent();
        _systemInfo = App.Services.GetRequiredService<SystemInfoService>();
        _state = App.Services.GetRequiredService<WorkbenchState>();
        Loaded += async (_, _) => await LoadOverviewAsync();
    }

    private async void RefreshBtn_Click(object sender, RoutedEventArgs e) => await LoadOverviewAsync();

    private async Task LoadOverviewAsync()
    {
        RefreshBtn.IsEnabled = false;
        SubtitleText.Text = "Lendo hardware, S.M.A.R.T., memória e bateria...";
        try
        {
            var data = await _systemInfo.CollectOverviewAsync();
            _state.CurrentOverview = data;

            HealthScoreText.Text = data.HealthScore.ToString();
            HealthStatusTitle.Text = $"Estado Geral: {data.HealthStatusLabel}";
            ScoreBadge.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(
                data.HealthScore >= 85 ? "#16A34A" : data.HealthScore >= 65 ? "#D97706" : "#DC2626"));

            OsSummaryText.Text = $"{data.OsName} ({data.OsArchitecture}) — {data.MachineName}";
            UptimeText.Text = $"Tempo ligado: {(int)data.Uptime.TotalHours}h {data.Uptime.Minutes}m";
            ChassisTypeText.Text = data.IsLaptop
                ? (data.Battery != null ? $"Notebook (Bateria: {data.Battery.ChargePercent}% • Saúde {data.Battery.HealthPercent:F0}%)" : "Notebook")
                : "Desktop / Workstation";
            BiosText.Text = $"BIOS: {data.BiosVersion}";

            // CPU
            CpuBadge.Brand = data.CpuBrand;
            CpuNameText.Text = data.CpuName;
            CpuMetaText.Text = $"{data.CpuCores} núcleos / {data.CpuThreads} threads • Max {data.CpuMaxClockMhz} MHz";

            // GPU
            var gpu = data.Gpus.FirstOrDefault();
            if (gpu != null)
            {
                GpuBadge.Brand = gpu.Brand;
                GpuNameText.Text = gpu.Name;
                GpuMetaText.Text = $"VRAM: {(gpu.VramGb > 0 ? $"{gpu.VramGb:F1} GB" : "Compartilhada")} • Driver: {gpu.DriverVersion} • {gpu.Resolution}";
            }

            // Motherboard
            MbBadge.Brand = data.MotherboardBrand;
            MbNameText.Text = $"{data.MotherboardManufacturer} {data.MotherboardModel}".Trim();
            MbMetaText.Text = $"BIOS {data.BiosVersion} ({data.BiosDate})";

            // RAM
            RamBadge.Brand = data.RamModules.FirstOrDefault()?.Brand ?? new HardwareBrandInfo { Key = BrandKey.GenericRam, ShortTag = "RAM", PrimaryHex = "#10B981", SecondaryHex = "#047857" };
            RamNameText.Text = $"{data.TotalRamGb:F1} GB ({data.AvailableRamGb:F1} GB livres)";
            var ramSummary = data.RamModules.Count > 0
                ? string.Join(" + ", data.RamModules.Select(m => $"{m.CapacityGb:F0}GB {m.MemoryType} {m.SpeedMhz}MHz"))
                : "Módulos não detalhados via SMBIOS";
            RamMetaText.Text = $"Slots: {data.UsedMemorySlots}/{data.TotalMemorySlots} • {ramSummary}";

            // Per-slot RAM visual cards (occupied + free slots)
            RamSlotsHeader.Text = $"Slots de Memória RAM ({data.UsedMemorySlots} de {data.TotalMemorySlots} ocupados • Total: {data.TotalRamGb:F1} GB)";
            var slotCards = new List<object>();
            int slotNum = 1;
            foreach (var m in data.RamModules)
            {
                slotCards.Add(new
                {
                    Brand = m.Brand,
                    SlotTitle = $"Slot {slotNum++} — {(string.IsNullOrWhiteSpace(m.BankLabel) ? "Ocupado" : m.BankLabel)}",
                    SpecLine = $"{m.CapacityGb:F0} GB {m.MemoryType} @ {m.SpeedMhz} MHz",
                    DetailLine = $"{(string.IsNullOrWhiteSpace(m.Manufacturer) ? "Fabricante N/D" : m.Manufacturer)} • {m.PartNumber}"
                });
            }
            for (int free = data.RamModules.Count; free < data.TotalMemorySlots; free++)
            {
                slotCards.Add(new
                {
                    Brand = new HardwareBrandInfo { Key = BrandKey.GenericRam, ShortTag = "LIVRE", PrimaryHex = "#475569", SecondaryHex = "#334155" },
                    SlotTitle = $"Slot {slotNum++} — Slot Livre",
                    SpecLine = "Disponível para Upgrade",
                    DetailLine = "Você pode instalar mais um pente aqui"
                });
            }
            RamSlotsList.ItemsSource = slotCards;

            DrivesList.ItemsSource = data.StorageDrives;
            AlertsList.ItemsSource = data.Alerts;
            SubtitleText.Text = $"Última triagem realizada às {DateTime.Now:HH:mm:ss}";
        }
        finally
        {
            RefreshBtn.IsEnabled = true;
        }
    }
}
