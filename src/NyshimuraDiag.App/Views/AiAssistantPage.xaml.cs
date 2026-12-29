using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using NyshimuraDiag.App.Services;
using NyshimuraDiag.Core.Models;
using NyshimuraDiag.Core.Services;

namespace NyshimuraDiag.App.Views;

public partial class AiAssistantPage : UserControl
{
    private static readonly string PromptHistoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NyshimuraDiag", "ai_prompt_history.json");

    private readonly AiAssistantService _ai;
    private readonly SystemInfoService _sysInfo;
    private readonly HardwareMonitorService _monitor;
    private readonly WorkbenchState _state;
    private readonly List<(string Role, string Text)> _chatHistory = new();
    private readonly List<string> _promptHistory = new();
    private int _promptHistoryIndex;
    private string _promptDraft = "";
    private readonly System.Windows.Threading.DispatcherTimer _usageTimer;
    private AiProviderConfig _config;
    private bool _keyVisible;

    private static string MaskKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return "";
        if (key.Length <= 10) return new string('•', key.Length);
        return $"{key[..6]}{new string('•', 16)}{key[^4..]}";
    }

    public AiAssistantPage()
    {
        InitializeComponent();
        _ai = App.Services.GetRequiredService<AiAssistantService>();
        _sysInfo = App.Services.GetRequiredService<SystemInfoService>();
        _monitor = App.Services.GetRequiredService<HardwareMonitorService>();
        _state = App.Services.GetRequiredService<WorkbenchState>();

        _config = _ai.LoadConfig();
        ApiKeyBox.Text = MaskKey(_config.ApiKey);

        if (!string.IsNullOrWhiteSpace(_config.ApiKey) && !string.IsNullOrWhiteSpace(_config.Model))
        {
            StatusDot.Background = new SolidColorBrush(Color.FromRgb(34, 197, 94));
            ConfigStatusText.Text = $"Conectado ({_config.Provider} • {_config.Model})";
        }

        AddAiMessage("Nyshimura IA",
            "Olá! Sou seu assistente de diagnóstico.\n\n" +
            "- Cole sua **chave de API** OU o **comando cURL completo** (do Google AI Studio, Groq ou OpenAI) acima e clique em **Conectar Automaticamente**.\n" +
            "- Sua chave fica **ofuscada automaticamente** para proteger sua privacidade em prints!\n" +
            "- Agora também crio **links âncora clicáveis** para abrir sessões e **preencher backups automaticamente** (ex: *\"prepara o backup de todo o meu perfil na Área de Trabalho\"*).");

        _usageTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _usageTimer.Tick += (_, _) => UpdateUsageThermometer();
        _usageTimer.Start();
        UpdateUsageThermometer();
        LoadPromptHistory();
    }

    private void LoadPromptHistory()
    {
        try
        {
            if (File.Exists(PromptHistoryPath))
            {
                var saved = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(PromptHistoryPath));
                if (saved != null)
                    _promptHistory.AddRange(saved.Where(s => !string.IsNullOrWhiteSpace(s)).TakeLast(50));
            }
        }
        catch { }
        _promptHistoryIndex = _promptHistory.Count;
    }

    private void RecordPromptHistory(string prompt)
    {
        var clean = (prompt ?? "").Trim();
        if (string.IsNullOrWhiteSpace(clean)) return;
        if (_promptHistory.Count == 0 || !_promptHistory[^1].Equals(clean, StringComparison.Ordinal))
            _promptHistory.Add(clean);
        while (_promptHistory.Count > 50)
            _promptHistory.RemoveAt(0);
        _promptHistoryIndex = _promptHistory.Count;
        _promptDraft = "";

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PromptHistoryPath)!);
            File.WriteAllText(PromptHistoryPath, JsonSerializer.Serialize(_promptHistory));
        }
        catch { }
    }

    private static string FormatTokens(long tokens) =>
        tokens >= 1000 ? $"{tokens / 1000.0:F1}k" : tokens.ToString();

    private void UpdateUsageThermometer()
    {
        var provider = string.IsNullOrWhiteSpace(_config.Provider) ? "Gemini" : _config.Provider;
        var stats = _ai.GetUsageStats(provider);
        int rpm = stats.RequestsLastMinute;
        int rpmLimit = Math.Max(1, stats.EstimatedRpmLimit);
        int cooldown = stats.CooldownSecondsRemaining;
        int lastTot = stats.LastPromptTokens + stats.LastOutputTokens;

        var lastStr = lastTot > 0 ? $" (última: ~{FormatTokens(lastTot)})" : "";
        UsageThermometerText.Text =
            $"🌡 Termômetro ({provider}): {rpm}/{rpmLimit} req/min  •  {stats.RequestsToday}/{stats.EstimatedRpdLimit} hoje  •  ~{FormatTokens(stats.TokensToday)} tokens{lastStr}";

        if (cooldown > 0)
        {
            double pct = Math.Clamp((cooldown / 60.0) * 100.0, 5, 100);
            UsageThermometerBar.Value = pct;
            UsageThermometerBar.Foreground = new SolidColorBrush(Color.FromRgb(239, 68, 68));
            CooldownBadgeBorder.Background = new SolidColorBrush(Color.FromArgb(40, 239, 68, 68));
            CooldownBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(248, 113, 113));
            CooldownBadgeText.Text = $"⏳ Resfriando API: {cooldown}s (limite do plano gratuito)";
        }
        else
        {
            double rpmPct = Math.Clamp((rpm / (double)rpmLimit) * 100.0, 0, 100);
            double rpdPct = Math.Clamp((stats.RequestsToday / (double)Math.Max(1, stats.EstimatedRpdLimit)) * 100.0, 0, 100);
            double heat = Math.Max(rpmPct, rpdPct);
            UsageThermometerBar.Value = heat;

            if (heat >= 80)
            {
                UsageThermometerBar.Foreground = new SolidColorBrush(Color.FromRgb(245, 158, 11));
                CooldownBadgeBorder.Background = new SolidColorBrush(Color.FromArgb(40, 245, 158, 11));
                CooldownBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(251, 191, 36));
                CooldownBadgeText.Text = "⚠ Perto do limite/min — aguarde alguns segundos";
            }
            else if (heat >= 50)
            {
                UsageThermometerBar.Foreground = new SolidColorBrush(Color.FromRgb(56, 189, 248));
                CooldownBadgeBorder.Background = new SolidColorBrush(Color.FromArgb(35, 56, 189, 248));
                CooldownBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(56, 189, 248));
                CooldownBadgeText.Text = "⚡ Uso moderado — chave saudável";
            }
            else
            {
                UsageThermometerBar.Foreground = new SolidColorBrush(Color.FromRgb(34, 197, 94));
                CooldownBadgeBorder.Background = new SolidColorBrush(Color.FromArgb(35, 34, 197, 94));
                CooldownBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(34, 197, 94));
                CooldownBadgeText.Text = "✔ Livre para perguntar";
            }
        }
    }

    private void ToggleKeyVisibilityBtn_Click(object sender, RoutedEventArgs e)
    {
        _keyVisible = !_keyVisible;
        ToggleKeyText.Text = _keyVisible ? "🙈 Ocultar" : "👁 Mostrar";
        if (!string.IsNullOrWhiteSpace(_config.ApiKey))
            ApiKeyBox.Text = _keyVisible ? _config.ApiKey : MaskKey(_config.ApiKey);
    }

    private void ForgetKeyBtn_Click(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show(
            "Deseja apagar a chave de API salva neste computador?\n\nIsso remove o arquivo criptografado local (ideal ao terminar o atendimento em um PC de cliente).",
            "Nyshimura Diag — Esquecer Chave de IA", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        _ai.ClearConfig();
        _config = new AiProviderConfig();
        _keyVisible = false;
        ToggleKeyText.Text = "👁 Mostrar";
        ApiKeyBox.Text = "";
        StatusDot.Background = new SolidColorBrush(Color.FromRgb(148, 163, 184));
        ConfigStatusText.Text = "Chave removida com segurança deste PC. Cole uma nova chave quando quiser conectar.";
        UpdateUsageThermometer();
    }

    private async void ConnectBtn_Click(object sender, RoutedEventArgs e)
    {
        var raw = ApiKeyBox.Text.Trim();
        if (raw.Contains('•') && !string.IsNullOrWhiteSpace(_config.ApiKey))
            raw = _config.ApiKey;
        if (string.IsNullOrWhiteSpace(raw))
        {
            ConfigStatusText.Text = "Cole sua chave de API ou comando cURL primeiro.";
            return;
        }

        ConnectBtn.IsEnabled = false;
        AiActivityBanner.Visibility = Visibility.Visible;
        StatusDot.Background = new SolidColorBrush(Color.FromRgb(245, 158, 11));
        var sw = Stopwatch.StartNew();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (_, _) => AiActivityTimerText.Text = $"{sw.Elapsed.TotalSeconds:F0}s";
        timer.Start();

        try
        {
            var (parsedProv, parsedKey, parsedModel, _, wasCurl) = _ai.ParseKeyOrCurl(raw);
            if (string.IsNullOrWhiteSpace(parsedKey))
            {
                ConfigStatusText.Text = "Não consegui encontrar a chave de API no texto colado.";
                StatusDot.Background = new SolidColorBrush(Color.FromRgb(239, 68, 68));
                return;
            }

            ApiKeyBox.Text = _keyVisible ? parsedKey : MaskKey(parsedKey);
            var progress = new Progress<string>(msg => Dispatcher.Invoke(() => AiActivityStepText.Text = msg));

            if (wasCurl && !string.IsNullOrWhiteSpace(parsedModel))
            {
                AiActivityStepText.Text = $"cURL detectado! Testando {parsedProv} • {parsedModel}...";
                var cfg = new AiProviderConfig { Provider = parsedProv, ApiKey = parsedKey, Model = parsedModel };
                var testReply = await _ai.AskAsync(cfg, "Responda apenas OK.", "ping", progress);
                if (!testReply.StartsWith("Erro") && !testReply.StartsWith("Não foi possível"))
                {
                    _config = cfg;
                    _ai.SaveConfig(_config);
                    ConfigStatusText.Text = $"✔ Conectado via cURL ({_config.Provider} • {_config.Model})!";
                    StatusDot.Background = new SolidColorBrush(Color.FromRgb(34, 197, 94));
                    return;
                }
            }

            var (ok, provider, model, status) = await _ai.AutoProbeWorkingModelAsync(parsedKey, progress);

            ConfigStatusText.Text = status;
            if (ok)
            {
                _config = new AiProviderConfig { Provider = provider, ApiKey = parsedKey, Model = model };
                StatusDot.Background = new SolidColorBrush(Color.FromRgb(34, 197, 94));
            }
            else
            {
                StatusDot.Background = new SolidColorBrush(Color.FromRgb(239, 68, 68));
            }
        }
        finally
        {
            timer.Stop();
            AiActivityBanner.Visibility = Visibility.Collapsed;
            ConnectBtn.IsEnabled = true;
        }
    }

    private void OpenKeyUrl_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Wpf.Ui.Controls.Button btn && btn.Tag is string url)
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    private async void QuickAsk_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Wpf.Ui.Controls.Button btn && btn.Tag is string prompt)
            await SendQuestionAsync(prompt);
    }

    private async void SendBtn_Click(object sender, RoutedEventArgs e)
    {
        var q = QuestionBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(q)) return;
        RecordPromptHistory(q);
        QuestionBox.Text = "";
        await SendQuestionAsync(q);
    }

    private async void QuestionBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            e.Handled = true;
            var q = QuestionBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(q)) return;
            RecordPromptHistory(q);
            QuestionBox.Text = "";
            await SendQuestionAsync(q);
            return;
        }

        if (e.Key == Key.Up)
        {
            if (_promptHistory.Count == 0) return;
            if (_promptHistoryIndex == _promptHistory.Count)
                _promptDraft = QuestionBox.Text;
            if (_promptHistoryIndex > 0)
                _promptHistoryIndex--;
            QuestionBox.Text = _promptHistory[_promptHistoryIndex];
            QuestionBox.CaretIndex = QuestionBox.Text.Length;
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            if (_promptHistory.Count == 0) return;
            if (_promptHistoryIndex < _promptHistory.Count)
                _promptHistoryIndex++;
            QuestionBox.Text = _promptHistoryIndex == _promptHistory.Count
                ? _promptDraft
                : _promptHistory[_promptHistoryIndex];
            QuestionBox.CaretIndex = QuestionBox.Text.Length;
            e.Handled = true;
        }
    }

    private async Task SendQuestionAsync(string question)
    {
        SendBtn.IsEnabled = false;
        if (!string.IsNullOrWhiteSpace(ApiKeyBox.Text) && !ApiKeyBox.Text.Contains('•'))
        {
            var (p, k, m, _, wasCurl) = _ai.ParseKeyOrCurl(ApiKeyBox.Text);
            if (!string.IsNullOrWhiteSpace(k)) _config.ApiKey = k;
            if (wasCurl && !string.IsNullOrWhiteSpace(m)) { _config.Provider = p; _config.Model = m; }
        }

        AddUserMessage(question);

        var sw = Stopwatch.StartNew();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (_, _) => AiActivityTimerText.Text = $"{sw.Elapsed.TotalSeconds:F0}s";
        AiActivityBanner.Visibility = Visibility.Visible;
        timer.Start();

        void SetStep(string text) => Dispatcher.Invoke(() => AiActivityStepText.Text = text);

        try
        {
            // Auto-probe silently if no working model is locked yet
            if (string.IsNullOrWhiteSpace(_config.Model) && !string.IsNullOrWhiteSpace(_config.ApiKey))
            {
                var (ok, prov, mod, status) = await _ai.AutoProbeWorkingModelAsync(_config.ApiKey, new Progress<string>(SetStep));
                ConfigStatusText.Text = status;
                if (ok)
                {
                    _config.Provider = prov;
                    _config.Model = mod;
                    StatusDot.Background = new SolidColorBrush(Color.FromRgb(34, 197, 94));
                }
            }

            SetStep("1/4 • Coletando especificações de hardware e sensores...");
            var overview = _state.CurrentOverview ?? await _sysInfo.CollectOverviewAsync();
            _state.CurrentOverview = overview;
            var snap = _monitor.LatestSnapshot;

            if (_state.CriticalEvents.Count == 0)
            {
                SetStep("2/4 • Lendo histórico de Telas Azuis (BSOD) e erros do Windows...");
                var diag = App.Services.GetRequiredService<DiagnosticsAndRecoveryService>();
                var bsodKb = App.Services.GetRequiredService<BsodKnowledgeService>();
                var (issues, dumps) = await diag.ScanSystemErrorsAsync();
                _state.CriticalEvents = issues;
                _state.BsodMinidumps = dumps;
                _state.BsodCount = dumps.Count;
                _state.MatchedBsodGuides = issues
                    .Select(i => bsodKb.MatchFromText($"{i.Source} Event {i.EventId} {i.Message}"))
                    .Where(g => g != null)
                    .Cast<BsodGuideEntry>()
                    .DistinctBy(g => g.Code)
                    .ToList();
            }

            SetStep("3/4 • Montando dossiê completo do PC...");
            var ctx = _ai.BuildDiagnosticContext(
                overview, snap, _state.DriverErrorCount, _state.BsodCount, _state.StressResults,
                _state.BsodMinidumps, _state.CriticalEvents, _state.MatchedBsodGuides, _state.ProblemDrivers);

            // Include recent conversation turns so follow-up questions keep full context
            var promptWithHistory = question;
            if (_chatHistory.Count > 0)
            {
                var histSb = new System.Text.StringBuilder();
                histSb.AppendLine("=== HISTÓRICO RECENTE DA CONVERSA ===");
                foreach (var (role, txt) in _chatHistory.TakeLast(6))
                    histSb.AppendLine($"{role}: {txt}");
                histSb.AppendLine();
                histSb.AppendLine("NOVA PERGUNTA DO USUÁRIO:");
                histSb.Append(question);
                promptWithHistory = histSb.ToString();
            }

            var progress = new Progress<string>(msg => SetStep($"4/4 • {msg}"));
            var answer = await _ai.AskAsync(_config, ctx, promptWithHistory, progress);

            // Save successful turns to short-term chat memory
            if (!answer.StartsWith("⏳") && !answer.StartsWith("⏱️") && !answer.StartsWith("Não foi possível") && !answer.StartsWith("Erro "))
            {
                _chatHistory.Add(("Usuário", question));
                var (cleanAns, _) = AiAssistantService.ParseActionLinks(answer);
                _chatHistory.Add(("Assistente", cleanAns.Length > 1200 ? cleanAns[..1200] + "..." : cleanAns));
            }

            ConfigStatusText.Text = $"Conectado ({_config.Provider} • {_config.Model})";
            StatusDot.Background = new SolidColorBrush(Color.FromRgb(34, 197, 94));
            UpdateUsageThermometer();
            timer.Stop();
            AiActivityBanner.Visibility = Visibility.Collapsed;
            await AddAiMessageAnimatedAsync($"Nyshimura IA • {_config.Model}", answer);
        }
        finally
        {
            timer.Stop();
            AiActivityBanner.Visibility = Visibility.Collapsed;
            SendBtn.IsEnabled = true;
        }
    }

    private void AddUserMessage(string text)
    {
        var bubble = new Border
        {
            MaxWidth = 640,
            HorizontalAlignment = HorizontalAlignment.Right,
            CornerRadius = new CornerRadius(14, 14, 4, 14),
            Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(60, 6, 4, 10),
            Background = new LinearGradientBrush(Color.FromRgb(2, 132, 199), Color.FromRgb(37, 99, 235), 45)
        };
        bubble.Child = new TextBox
        {
            Text = text,
            IsReadOnly = true,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Padding = new Thickness(0),
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            FontSize = 13.5,
            TextWrapping = TextWrapping.Wrap
        };
        ChatMessagesPanel.Children.Add(bubble);
        ChatScroller.ScrollToEnd();
    }

    private void AddAiMessage(string senderLabel, string markdown)
    {
        var (cleanMarkdown, actions) = AiAssistantService.ParseActionLinks(markdown);
        var (_, stack, doc) = CreateAiBubbleCard(senderLabel, cleanMarkdown);
        foreach (var rawLine in cleanMarkdown.Replace("\r\n", "\n").Split('\n'))
        {
            var para = CreateMarkdownParagraph(rawLine, populateInlines: true);
            if (para != null) doc.Blocks.Add(para);
        }
        AppendActionButtons(stack, actions);
        ChatScroller.ScrollToEnd();
    }

    private async Task AddAiMessageAnimatedAsync(string senderLabel, string markdown)
    {
        var (cleanMarkdown, actions) = AiAssistantService.ParseActionLinks(markdown);
        var (_, stack, doc) = CreateAiBubbleCard(senderLabel, cleanMarkdown);
        var lines = cleanMarkdown.Replace("\r\n", "\n").Split('\n');

        foreach (var rawLine in lines)
        {
            var line = rawLine.TrimEnd();
            if (string.IsNullOrWhiteSpace(line))
            {
                doc.Blocks.Add(new Paragraph { Margin = new Thickness(0, 0, 0, 6), FontSize = 4 });
                continue;
            }

            var para = CreateMarkdownParagraph(line, populateInlines: false);
            if (para == null) continue;
            doc.Blocks.Add(para);

            // Animate typing smoothly chunk by chunk, then apply final rich Markdown formatting
            var plainClean = line.TrimStart('#', ' ');
            bool isBullet = line.TrimStart().StartsWith("- ") || line.TrimStart().StartsWith("* ");
            if (isBullet)
                plainClean = line.TrimStart()[2..];
            var cleanDisplay = plainClean.Replace("**", "").Replace("`", "");

            para.Inlines.Clear();
            if (isBullet)
                para.Inlines.Add(new Run("•  ") { FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(56, 189, 248)) });

            var typingRun = new Run("");
            para.Inlines.Add(typingRun);

            var words = cleanDisplay.Split(' ');
            var built = new System.Text.StringBuilder();
            for (int i = 0; i < words.Length; i++)
            {
                if (i > 0) built.Append(' ');
                built.Append(words[i]);
                typingRun.Text = built.ToString() + " ▍";
                ChatScroller.ScrollToEnd();
                await Task.Delay(16);
            }

            // Replace with final crisp formatted bold/code inlines (fully selectable & copyable)
            para.Inlines.Clear();
            if (isBullet)
                para.Inlines.Add(new Run("•  ") { FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(56, 189, 248)) });
            AppendFormattedInlines(para.Inlines, plainClean);
            ChatScroller.ScrollToEnd();
        }

        AppendActionButtons(stack, actions);
        ChatScroller.ScrollToEnd();
    }

    private void AppendActionButtons(StackPanel stack, List<AiActionLink> actions)
    {
        if (actions.Count == 0) return;

        var panel = new WrapPanel { Margin = new Thickness(0, 10, 0, 2) };
        foreach (var action in actions)
        {
            var captured = action;
            bool hasPrefill = captured.Params.Count > 0;
            var btn = new Wpf.Ui.Controls.Button
            {
                Appearance = hasPrefill ? Wpf.Ui.Controls.ControlAppearance.Primary : Wpf.Ui.Controls.ControlAppearance.Secondary,
                Padding = new Thickness(12, 7, 12, 7),
                Margin = new Thickness(0, 0, 8, 6),
                Cursor = Cursors.Hand,
                ToolTip = hasPrefill
                    ? $"Abrir sessão '{captured.Route}' e preencher automaticamente os campos"
                    : $"Ir direto para a sessão '{captured.Route}'",
                Content = new TextBlock
                {
                    Text = $"{(hasPrefill ? "⚡" : "🔗")} {captured.Label}",
                    FontSize = 12.5,
                    FontWeight = FontWeights.SemiBold
                }
            };
            btn.Click += (_, _) => _state.RequestActionLink(captured);
            panel.Children.Add(btn);
        }
        stack.Children.Add(panel);
    }

    private (Border Card, StackPanel Stack, FlowDocument Doc) CreateAiBubbleCard(string senderLabel, string copyableText)
    {
        var card = new Border
        {
            MaxWidth = 760,
            HorizontalAlignment = HorizontalAlignment.Left,
            CornerRadius = new CornerRadius(14, 14, 14, 4),
            Padding = new Thickness(16, 12, 16, 12),
            Margin = new Thickness(4, 4, 60, 12),
            BorderThickness = new Thickness(1)
        };
        card.SetResourceReference(Border.BackgroundProperty, "SubtleFillColorSecondaryBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");

        var stack = new StackPanel();

        // Header with sender label + 1-click Copy button
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var copyTextBlock = new TextBlock { Text = "📋 Copiar", FontSize = 11.5 };
        var copyBtn = new Wpf.Ui.Controls.Button
        {
            Appearance = Wpf.Ui.Controls.ControlAppearance.Transparent,
            Padding = new Thickness(7, 2, 7, 2),
            Cursor = Cursors.Hand,
            ToolTip = "Copiar toda a resposta (você também pode selecionar qualquer trecho com o mouse e pressionar Ctrl+C)",
            Content = copyTextBlock
        };
        DockPanel.SetDock(copyBtn, Dock.Right);
        copyBtn.Click += async (_, _) =>
        {
            try
            {
                Clipboard.SetText(copyableText);
                copyTextBlock.Text = "✔ Copiado!";
                await Task.Delay(1500);
                copyTextBlock.Text = "📋 Copiar";
            }
            catch { }
        };
        header.Children.Add(copyBtn);
        header.Children.Add(new TextBlock
        {
            Text = $"✨ {senderLabel}",
            FontSize = 11.5,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = new SolidColorBrush(Color.FromRgb(56, 189, 248))
        });
        stack.Children.Add(header);

        // Selectable, borderless RichTextBox for full multi-paragraph copy support
        var doc = new FlowDocument { PagePadding = new Thickness(0) };
        var rtb = new RichTextBox
        {
            Document = doc,
            IsReadOnly = true,
            IsDocumentEnabled = true,
            IsUndoEnabled = false,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Padding = new Thickness(0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        rtb.SetResourceReference(RichTextBox.ForegroundProperty, "TextFillColorPrimaryBrush");
        rtb.PreviewMouseWheel += (_, e) =>
        {
            e.Handled = true;
            ChatScroller.ScrollToVerticalOffset(ChatScroller.VerticalOffset - e.Delta / 3.0);
        };
        stack.Children.Add(rtb);

        card.Child = stack;
        ChatMessagesPanel.Children.Add(card);
        ChatScroller.ScrollToEnd();
        return (card, stack, doc);
    }

    private static Paragraph? CreateMarkdownParagraph(string rawLine, bool populateInlines)
    {
        var line = rawLine.TrimEnd();
        if (string.IsNullOrWhiteSpace(line))
            return new Paragraph { Margin = new Thickness(0, 0, 0, 6), FontSize = 4 };

        if (line.StartsWith("### ") || line.StartsWith("## ") || line.StartsWith("# "))
        {
            var headingText = line.TrimStart('#', ' ');
            var p = new Paragraph
            {
                FontSize = line.StartsWith("# ") ? 16 : 14.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 6, 0, 3)
            };
            if (populateInlines) AppendFormattedInlines(p.Inlines, headingText);
            return p;
        }

        if (line.TrimStart().StartsWith("- ") || line.TrimStart().StartsWith("* "))
        {
            var bulletText = line.TrimStart()[2..];
            var p = new Paragraph
            {
                FontSize = 13.5,
                LineHeight = 21,
                Margin = new Thickness(10, 2, 0, 2)
            };
            if (populateInlines)
            {
                p.Inlines.Add(new Run("•  ") { FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(56, 189, 248)) });
                AppendFormattedInlines(p.Inlines, bulletText);
            }
            return p;
        }

        var bodyP = new Paragraph
        {
            FontSize = 13.5,
            LineHeight = 21,
            Margin = new Thickness(0, 2, 0, 2)
        };
        if (populateInlines) AppendFormattedInlines(bodyP.Inlines, line);
        return bodyP;
    }

    private static void AppendFormattedInlines(InlineCollection inlines, string text)
    {
        // Parse **bold** and `code` tokens cleanly
        var pattern = @"(\*\*[^*]+\*\*|`[^`]+`)";
        int last = 0;
        foreach (Match m in Regex.Matches(text, pattern))
        {
            if (m.Index > last)
                inlines.Add(new Run(text[last..m.Index]));

            var tok = m.Value;
            if (tok.StartsWith("**") && tok.EndsWith("**"))
                inlines.Add(new Run(tok[2..^2]) { FontWeight = FontWeights.Bold });
            else if (tok.StartsWith("`") && tok.EndsWith("`"))
                inlines.Add(new Run($" {tok[1..^1]} ")
                {
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 12.5,
                    Foreground = new SolidColorBrush(Color.FromRgb(56, 189, 248))
                });
            last = m.Index + m.Length;
        }
        if (last < text.Length)
            inlines.Add(new Run(text[last..]));
    }
}
