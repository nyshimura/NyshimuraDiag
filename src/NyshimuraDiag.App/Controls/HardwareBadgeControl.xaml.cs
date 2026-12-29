using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NyshimuraDiag.Core.Models;

namespace NyshimuraDiag.App.Controls;

public partial class HardwareBadgeControl : UserControl
{
    public static readonly DependencyProperty BrandProperty =
        DependencyProperty.Register(nameof(Brand), typeof(HardwareBrandInfo), typeof(HardwareBadgeControl),
            new PropertyMetadata(null, OnBrandChanged));

    public HardwareBrandInfo? Brand
    {
        get => (HardwareBrandInfo?)GetValue(BrandProperty);
        set => SetValue(BrandProperty, value);
    }

    public HardwareBadgeControl()
    {
        InitializeComponent();
    }

    private static void OnBrandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is HardwareBadgeControl ctrl && e.NewValue is HardwareBrandInfo info)
            ctrl.ApplyBrand(info);
    }

    private void ApplyBrand(HardwareBrandInfo info)
    {
        try
        {
            GradStart.Color = (Color)ColorConverter.ConvertFromString(info.PrimaryHex);
            GradEnd.Color = (Color)ColorConverter.ConvertFromString(info.SecondaryHex);
        }
        catch { }

        ToolTip = $"{info.BrandName} ({info.FamilyBadge})";

        // CPU-Z style iconic processor / GPU brand badges
        if (info.Key is BrandKey.IntelCore or BrandKey.IntelCoreUltra or BrandKey.IntelXeon
            or BrandKey.AmdRyzen or BrandKey.AmdThreadripper or BrandKey.NvidiaRtx or BrandKey.AmdRadeon)
        {
            OfficialLogoPanel.Visibility = Visibility.Collapsed;
            BrandEmblemPanel.Visibility = Visibility.Visible;
            VectorIconPanel.Visibility = Visibility.Collapsed;

            switch (info.Key)
            {
                case BrandKey.IntelCoreUltra:
                    EmblemTopText.Text = "intel";
                    EmblemMainText.Text = "CORE";
                    EmblemSubText.Text = "ULTRA";
                    break;
                case BrandKey.IntelCore:
                    EmblemTopText.Text = "intel";
                    EmblemMainText.Text = "CORE";
                    EmblemSubText.Text = info.FamilyBadge.Replace("Core", "", StringComparison.OrdinalIgnoreCase).Trim();
                    break;
                case BrandKey.IntelXeon:
                    EmblemTopText.Text = "intel";
                    EmblemMainText.Text = "XEON";
                    EmblemSubText.Text = "PRO";
                    break;
                case BrandKey.AmdRyzen:
                    EmblemTopText.Text = "AMD";
                    EmblemMainText.Text = "RYZEN";
                    EmblemSubText.Text = info.FamilyBadge.Replace("Ryzen", "", StringComparison.OrdinalIgnoreCase).Trim();
                    break;
                case BrandKey.AmdThreadripper:
                    EmblemTopText.Text = "AMD";
                    EmblemMainText.Text = "RYZEN";
                    EmblemSubText.Text = "TR";
                    break;
                case BrandKey.NvidiaRtx:
                    EmblemTopText.Text = "NVIDIA";
                    EmblemMainText.Text = "RTX";
                    EmblemSubText.Text = "GEFORCE";
                    break;
                case BrandKey.AmdRadeon:
                    EmblemTopText.Text = "AMD";
                    EmblemMainText.Text = "RADEON";
                    EmblemSubText.Text = "GRAPHICS";
                    break;
            }
            return;
        }

        BrandEmblemPanel.Visibility = Visibility.Collapsed;

        // Show official manufacturer logo PNG when available (Samsung, Kingston, Corsair, Crucial, Dell, Lenovo, HP, ASUS, MSI, WD, Seagate, Intel Arc/Iris, NVIDIA, etc.)
        if (!string.IsNullOrWhiteSpace(info.LogoUrl) && info.Key is not (BrandKey.Wifi or BrandKey.Ethernet or BrandKey.Bluetooth or BrandKey.Audio or BrandKey.Camera or BrandKey.ErrorDevice))
        {
            try
            {
                OfficialLogoImage.Source = new System.Windows.Media.Imaging.BitmapImage(new Uri(info.LogoUrl));
                OfficialLogoPanel.Visibility = Visibility.Visible;
                VectorIconPanel.Visibility = Visibility.Collapsed;
                return;
            }
            catch { }
        }

        OfficialLogoPanel.Visibility = Visibility.Collapsed;
        VectorIconPanel.Visibility = Visibility.Visible;
        TagText.Text = string.IsNullOrWhiteSpace(info.ShortTag) ? info.BrandName.ToUpperInvariant() : info.ShortTag;

        string pathData = info.Key switch
        {
            // Wi-Fi waves + antenna
            BrandKey.Wifi =>
                "M12,18 A2,2 0 1 0 12,22 A2,2 0 1 0 12,18 Z M7.5,14.5 C9.9,12.1 14.1,12.1 16.5,14.5 L15,16 C13.3,14.3 10.7,14.3 9,16 Z M4,11 C8.4,6.6 15.6,6.6 20,11 L18.5,12.5 C14.9,8.9 9.1,8.9 5.5,12.5 Z M1,7.5 C7.1,1.4 16.9,1.4 23,7.5 L21.5,9 C16.2,3.7 7.8,3.7 2.5,9 Z",
            // Ethernet / LAN port
            BrandKey.Ethernet or BrandKey.Realtek or BrandKey.GenericNetwork =>
                "M4,4 H20 V16 H15 V20 H9 V16 H4 Z M7,7 V13 H17 V7 Z M9,8 H10.5 V11 H9 Z M11.3,8 H12.8 V11 H11.3 Z M13.5,8 H15 V11 H13.5 Z",
            // Bluetooth official rune symbol
            BrandKey.Bluetooth =>
                "M11,2 L17.5,7.5 L13.2,12 L17.5,16.5 L11,22 V13.8 L7,17.5 L5.6,16.1 L10.2,12 L5.6,7.9 L7,6.5 L11,10.2 Z M12.8,5.8 V10.2 L15,8 Z M12.8,13.8 V18.2 L15,16 Z",
            // Speaker / Audio with waves
            BrandKey.Audio =>
                "M3,9 H7 L12,4 V20 L7,15 H3 Z M15.5,8.5 C17,10 17,14 15.5,15.5 L14.2,14.2 C15.1,13.3 15.1,10.7 14.2,9.8 Z M18,6 C21,9 21,15 18,18 L16.7,16.7 C18.9,14.5 18.9,9.5 16.7,7.3 Z",
            // Webcam / Camera
            BrandKey.Camera =>
                "M4,7 H7 L9,4 H15 L17,7 H20 C21.1,7 22,7.9 22,9 V18 C22,19.1 21.1,20 20,20 H4 C2.9,20 2,19.1 2,18 V9 C2,7.9 2.9,7 4,7 Z M12,9.5 A4,4 0 1 0 12,17.5 A4,4 0 1 0 12,9.5 Z",
            // GPU / Graphics Card (dual fan + PCIe connector)
            BrandKey.Nvidia or BrandKey.IntelArc or BrandKey.GenericGpu =>
                "M2,6 H22 V16 H2 Z M5,8.5 A2.5,2.5 0 1 0 10,8.5 A2.5,2.5 0 1 0 5,8.5 Z M13.5,8.5 A2.5,2.5 0 1 0 18.5,8.5 A2.5,2.5 0 1 0 13.5,8.5 Z M5,17 H14 V19 H5 Z",
            // Storage SSD/NVMe/HDD
            BrandKey.Samsung or BrandKey.Kingston or BrandKey.WesternDigital or BrandKey.Seagate or BrandKey.Crucial or BrandKey.SanDisk or BrandKey.Adata or BrandKey.Toshiba or BrandKey.GenericNvme or BrandKey.GenericSsd or BrandKey.GenericHdd =>
                "M4,4 H20 V20 H4 Z M7,7 H17 V13 H7 Z M7,15 H11 V17 H7 Z M14,15 H17 V17 H14 Z",
            // RAM module with pins
            BrandKey.Corsair or BrandKey.GenericRam =>
                "M2,7 H22 V15 H2 Z M5,9 H8 V13 H5 Z M10,9 H14 V13 H10 Z M16,9 H19 V13 H16 Z M4,16 H7 V18 H4 Z M10,16 H14 V18 H10 Z M17,16 H20 V18 H17 Z",
            // Battery
            BrandKey.GenericBattery =>
                "M3,7 H19 V17 H3 Z M20,10 H22 V14 H20 Z M6,10 H15 V14 H6 Z",
            // Error alert
            BrandKey.ErrorDevice =>
                "M12,2 L22,20 H2 Z M11,9 V14 H13 V9 Z M11,16 V18 H13 V16 Z",
            // CPU / Intel / AMD
            BrandKey.Intel or BrandKey.Amd or BrandKey.GenericCpu =>
                "M6,6 H18 V18 H6 Z M9,9 V15 H15 V9 Z M2,9 H5 V11 H2 Z M2,13 H5 V15 H2 Z M19,9 H22 V11 H19 Z M19,13 H22 V15 H19 Z M9,2 H11 V5 H9 Z M13,2 H15 V5 H13 Z M9,19 H11 V22 H9 Z M13,19 H15 V22 H13 Z",
            // Motherboard
            _ =>
                "M3,3 H21 V21 H3 Z M6,6 H12 V12 H6 Z M14,6 H18 V10 H14 Z M14,12 H18 V18 H14 Z M6,14 H12 V18 H6 Z"
        };

        try { BrandPath.Data = Geometry.Parse(pathData); } catch { }
    }
}
