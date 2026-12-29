using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NyshimuraDiag.App.Services;
using NyshimuraDiag.Core.Services;

namespace NyshimuraDiag.App.Views;

public partial class DiagnosticsPage : UserControl
{
    private readonly DiagnosticsAndRecoveryService _diag;
    private readonly BsodKnowledgeService _bsodKb;
    private readonly WorkbenchState _state;

    public DiagnosticsPage()
    {
        InitializeComponent();
        _diag = App.Services.GetRequiredService<DiagnosticsAndRecoveryService>();
        _bsodKb = App.Services.GetRequiredService<BsodKnowledgeService>();
        _state = App.Services.GetRequiredService<WorkbenchState>();

        BsodCatalogList.ItemsSource = _bsodKb.GetAllEntries();
        Loaded += async (_, _) => await ScanLogsAsync();
    }

    private void BsodSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        BsodCatalogList.ItemsSource = _bsodKb.Search(BsodSearchBox.Text);
    }

    private void DeadPixelBtn_Click(object sender, RoutedEventArgs e)
    {
        new DeadPixelWindow().ShowDialog();
        QuickTestOutput.Text = "Teste de Dead Pixel encerrado.";
    }

    private void KeyboardBtn_Click(object sender, RoutedEventArgs e)
    {
        new KeyboardTestWindow().ShowDialog();
        QuickTestOutput.Text = "Teste de Teclado encerrado.";
    }

    private async void AudioLeftBtn_Click(object sender, RoutedEventArgs e) => await PlayStereoToneAsync(-1.0f, "Canal ESQUERDO (L)");
    private async void AudioRightBtn_Click(object sender, RoutedEventArgs e) => await PlayStereoToneAsync(1.0f, "Canal DIREITO (R)");

    private async Task PlayStereoToneAsync(float pan, string label)
    {
        QuickTestOutput.Text = $"Reproduzindo som no {label} por 1.2s...";
        await Task.Run(() =>
        {
            try
            {
                var gen = new SignalGenerator(44100, 1)
                {
                    Gain = 0.25,
                    Frequency = pan < 0 ? 440 : 587,
                    Type = SignalGeneratorType.Sin
                };
                var stereo = new MonoToStereoSampleProvider(gen)
                {
                    LeftVolume = pan <= 0 ? 1.0f : 0.0f,
                    RightVolume = pan >= 0 ? 1.0f : 0.0f
                };
                using var output = new WaveOutEvent();
                output.Init(stereo);
                output.Play();
                Thread.Sleep(1200);
                output.Stop();
            }
            catch { }
        });
        QuickTestOutput.Text = $"Teste de áudio ({label}) concluído.";
    }

    private async void BatteryReportBtn_Click(object sender, RoutedEventArgs e)
    {
        QuickTestOutput.Text = "Gerando relatório oficial de bateria do Windows...";
        await _diag.RunRepairCommandAsync("BATTERYREPORT", new Progress<string>(m => QuickTestOutput.Text = m), CancellationToken.None);
    }

    private async void PingTestBtn_Click(object sender, RoutedEventArgs e)
    {
        QuickTestOutput.Text = "Testando qualidade da sua internet (latência, jitter e perda de pacotes)...";
        QuickTestOutput.Text = await _diag.RunPingDiagnosticAsync("8.8.8.8", 6);
    }

    private async void ScanEventsBtn_Click(object sender, RoutedEventArgs e) => await ScanLogsAsync();

    private async Task ScanLogsAsync()
    {
        ScanEventsBtn.IsEnabled = false;
        BsodSummaryText.Text = "Lendo logs críticos e pasta de Telas Azuis (Minidump)...";
        try
        {
            var (issues, dumps) = await _diag.ScanSystemErrorsAsync();
            _state.BsodCount = dumps.Count;
            _state.BsodMinidumps = dumps;
            _state.CriticalEvents = issues;
            EventLogGrid.ItemsSource = issues;

            // Match detected errors against BSOD Knowledge Base
            var matched = new List<BsodGuideEntry>();
            foreach (var issue in issues)
            {
                var text = $"{issue.Source} Event {issue.EventId} {issue.Message}";
                var hit = _bsodKb.MatchFromText(text);
                if (hit != null && !matched.Any(m => m.Code == hit.Code))
                    matched.Add(hit);
            }
            _state.MatchedBsodGuides = matched;
            MatchedSolutionsList.ItemsSource = matched.Take(4).ToList();

            BsodSummaryText.Text = dumps.Count == 0
                ? "Nenhuma Tela Azul recente encontrada neste computador"
                : $"{dumps.Count} registro(s) de Tela Azul (Minidump) encontrados!";
            BsodStatusCircle.Background = new System.Windows.Media.SolidColorBrush(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(dumps.Count == 0 ? "#16A34A" : "#DC2626"));
            BsodStatusIcon.Text = dumps.Count == 0 ? "✔" : "!";
            BsodListText.Text = dumps.Count > 0
                ? "Arquivos encontrados: " + string.Join("  •  ", dumps.Take(6))
                : (matched.Count > 0
                    ? $"Encontramos {matched.Count} alerta(s) no histórico do Windows com solução sugerida abaixo."
                    : "Seu Windows está estável. Você pode consultar qualquer código de Tela Azul na aba ao lado.");
        }
        finally
        {
            ScanEventsBtn.IsEnabled = true;
        }
    }
}
