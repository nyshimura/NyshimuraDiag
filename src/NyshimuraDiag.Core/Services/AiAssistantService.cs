using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using NyshimuraDiag.Core.Models;

namespace NyshimuraDiag.Core.Services;

public sealed class AiProviderConfig
{
    public string Provider { get; set; } = "Gemini"; // Gemini, OpenAI, Groq, OpenRouter
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "";
}

public sealed class AiUsageStats
{
    public string DateKey { get; set; } = DateTime.Now.ToString("yyyy-MM-dd");
    public string Provider { get; set; } = "Gemini";
    public int RequestsToday { get; set; }
    public long TokensToday { get; set; }
    public int LastPromptTokens { get; set; }
    public int LastOutputTokens { get; set; }
    public int EstimatedRpmLimit { get; set; } = 10;
    public int EstimatedRpdLimit { get; set; } = 250;
    public List<DateTime> RecentRequestsUtc { get; set; } = new();
    public DateTime? CooldownUntilUtc { get; set; }

    public int RequestsLastMinute
    {
        get
        {
            var cutoff = DateTime.UtcNow.AddSeconds(-60);
            return RecentRequestsUtc.Count(t => t >= cutoff);
        }
    }

    public int CooldownSecondsRemaining
    {
        get
        {
            if (!CooldownUntilUtc.HasValue) return 0;
            var rem = (int)Math.Ceiling((CooldownUntilUtc.Value - DateTime.UtcNow).TotalSeconds);
            return rem > 0 ? rem : 0;
        }
    }
}

public sealed class AiReplyResult
{
    public bool Success { get; set; }
    public string Text { get; set; } = "";
    public bool IsRateLimited { get; set; }
    public int RetryAfterSeconds { get; set; }
    public int PromptTokens { get; set; }
    public int OutputTokens { get; set; }
    public int TotalTokens => PromptTokens + OutputTokens;
    public string ModelUsed { get; set; } = "";
    public string ProviderUsed { get; set; } = "";
}

public sealed class AiAssistantService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(90) };
    private static readonly string ConfigPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NyshimuraDiag", "ai_config.json");
    private static readonly string UsagePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NyshimuraDiag", "ai_usage.json");

    private AiUsageStats? _usageCache;

    public AiUsageStats GetUsageStats(string? provider = null)
    {
        if (_usageCache == null)
        {
            try
            {
                if (File.Exists(UsagePath))
                    _usageCache = JsonSerializer.Deserialize<AiUsageStats>(File.ReadAllText(UsagePath));
            }
            catch { }
            _usageCache ??= new AiUsageStats();
        }

        var today = DateTime.Now.ToString("yyyy-MM-dd");
        if (_usageCache.DateKey != today)
        {
            _usageCache.DateKey = today;
            _usageCache.RequestsToday = 0;
            _usageCache.TokensToday = 0;
            _usageCache.RecentRequestsUtc.Clear();
            _usageCache.CooldownUntilUtc = null;
        }

        if (!string.IsNullOrWhiteSpace(provider))
        {
            _usageCache.Provider = provider;
            (_usageCache.EstimatedRpmLimit, _usageCache.EstimatedRpdLimit) = provider switch
            {
                "Groq" => (30, 1000),
                "OpenRouter" => (20, 200),
                "OpenAI" => (20, 500),
                _ => (10, 250) // Gemini free tier conservative visual gauge
            };
        }

        // Prune timestamps older than 65s
        var cutoff = DateTime.UtcNow.AddSeconds(-65);
        _usageCache.RecentRequestsUtc.RemoveAll(t => t < cutoff);
        if (_usageCache.CooldownUntilUtc.HasValue && _usageCache.CooldownUntilUtc.Value <= DateTime.UtcNow)
            _usageCache.CooldownUntilUtc = null;

        return _usageCache;
    }

    private void SaveUsageStats(AiUsageStats stats)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(UsagePath)!);
            File.WriteAllText(UsagePath, JsonSerializer.Serialize(stats, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    private void RecordRequestUsage(string provider, int promptTokens, int outputTokens, bool rateLimited, int retrySeconds)
    {
        var stats = GetUsageStats(provider);
        var now = DateTime.UtcNow;
        stats.RecentRequestsUtc.Add(now);
        stats.RequestsToday++;
        stats.LastPromptTokens = promptTokens;
        stats.LastOutputTokens = outputTokens;
        stats.TokensToday += promptTokens + outputTokens;

        if (rateLimited)
        {
            var wait = retrySeconds > 0 ? retrySeconds : 60;
            stats.CooldownUntilUtc = now.AddSeconds(wait);
        }
        else if (stats.RequestsLastMinute >= stats.EstimatedRpmLimit)
        {
            // Gentle proactive cooldown hint when reaching RPM ceiling
            var oldest = stats.RecentRequestsUtc.OrderBy(t => t).FirstOrDefault();
            var resetIn = Math.Max(10, (int)Math.Ceiling(60 - (now - oldest).TotalSeconds));
            stats.CooldownUntilUtc = now.AddSeconds(resetIn);
        }

        SaveUsageStats(stats);
    }

    private static readonly string[] ExcludedGeminiTokens =
    {
        "embedding", "tts", "image", "audio", "robotics", "computer-use",
        "veo", "imagen", "lyria", "aqa", "omni", "bisection", "deep-research"
    };

    private const string DpapiPrefix = "DPAPI:";

    public AiProviderConfig LoadConfig()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var cfg = JsonSerializer.Deserialize<AiProviderConfig>(File.ReadAllText(ConfigPath)) ?? new();
                if (!string.IsNullOrWhiteSpace(cfg.ApiKey))
                {
                    if (cfg.ApiKey.StartsWith(DpapiPrefix, StringComparison.Ordinal))
                    {
                        cfg.ApiKey = UnprotectString(cfg.ApiKey[DpapiPrefix.Length..]);
                    }
                    else
                    {
                        // Transparently migrate legacy plaintext key to DPAPI-encrypted storage
                        SaveConfig(cfg);
                    }
                }
                return cfg;
            }
        }
        catch { }
        return new AiProviderConfig();
    }

    public void SaveConfig(AiProviderConfig config)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        var toStore = new AiProviderConfig
        {
            Provider = config.Provider,
            Model = config.Model,
            ApiKey = string.IsNullOrWhiteSpace(config.ApiKey) ? "" : DpapiPrefix + ProtectString(config.ApiKey)
        };
        File.WriteAllText(ConfigPath, JsonSerializer.Serialize(toStore, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>
    /// Securely removes the saved API key and local AI config from this PC (ideal for workbench/client PCs).
    /// </summary>
    public void ClearConfig()
    {
        try { if (File.Exists(ConfigPath)) File.Delete(ConfigPath); } catch { }
    }

    private static string ProtectString(string plain)
    {
        var bytes = Encoding.UTF8.GetBytes(plain);
        var inBlob = new DATA_BLOB();
        var outBlob = new DATA_BLOB();
        try
        {
            inBlob.pbData = Marshal.AllocHGlobal(bytes.Length);
            inBlob.cbData = bytes.Length;
            Marshal.Copy(bytes, 0, inBlob.pbData, bytes.Length);

            if (!CryptProtectData(ref inBlob, "NyshimuraDiagApiKey", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out outBlob))
                return plain;

            var encrypted = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, encrypted, 0, outBlob.cbData);
            return Convert.ToBase64String(encrypted);
        }
        finally
        {
            if (inBlob.pbData != IntPtr.Zero) Marshal.FreeHGlobal(inBlob.pbData);
            if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
        }
    }

    private static string UnprotectString(string base64Cipher)
    {
        var cipherBytes = Convert.FromBase64String(base64Cipher);
        var inBlob = new DATA_BLOB();
        var outBlob = new DATA_BLOB();
        try
        {
            inBlob.pbData = Marshal.AllocHGlobal(cipherBytes.Length);
            inBlob.cbData = cipherBytes.Length;
            Marshal.Copy(cipherBytes, 0, inBlob.pbData, cipherBytes.Length);

            if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out outBlob))
                return "";

            var plainBytes = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, plainBytes, 0, outBlob.cbData);
            return Encoding.UTF8.GetString(plainBytes);
        }
        catch { return ""; }
        finally
        {
            if (inBlob.pbData != IntPtr.Zero) Marshal.FreeHGlobal(inBlob.pbData);
            if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DATA_BLOB { public int cbData; public IntPtr pbData; }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref DATA_BLOB pDataIn, string? szDataDescr, IntPtr pOptionalEntropy, IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DATA_BLOB pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(ref DATA_BLOB pDataIn, IntPtr ppszDataDescr, IntPtr pOptionalEntropy, IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DATA_BLOB pDataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);

    public (string Provider, string ApiKey, string Model, string EndpointUrl, bool WasCurl) ParseKeyOrCurl(string rawInput)
    {
        var text = (rawInput ?? "").Trim();
        if (!text.Contains("curl", StringComparison.OrdinalIgnoreCase) && !text.Contains("http", StringComparison.OrdinalIgnoreCase))
        {
            return (DetectProviderFromKey(text), text, "", "", false);
        }

        string url = "";
        string key = "";
        string model = "";

        var urlMatch = System.Text.RegularExpressions.Regex.Match(text, @"https?://[^\s'""\\]+");
        if (urlMatch.Success) url = urlMatch.Value.Trim();

        // Extract x-goog-api-key or Authorization: Bearer or ?key=
        var googKey = System.Text.RegularExpressions.Regex.Match(text, @"x-goog-api-key\s*:\s*([^\s'""\\]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (googKey.Success) key = googKey.Groups[1].Value.Trim();

        if (string.IsNullOrEmpty(key))
        {
            var bearer = System.Text.RegularExpressions.Regex.Match(text, @"Bearer\s+([^\s'""\\]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (bearer.Success) key = bearer.Groups[1].Value.Trim();
        }
        if (string.IsNullOrEmpty(key))
        {
            var qKey = System.Text.RegularExpressions.Regex.Match(text, @"[?&]key=([^\s'""&\\]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (qKey.Success) key = qKey.Groups[1].Value.Trim();
        }

        // Extract "model": "..." or /models/<name>:
        var modJson = System.Text.RegularExpressions.Regex.Match(text, @"""model""\s*:\s*""([^""]+)""");
        if (modJson.Success) model = modJson.Groups[1].Value.Trim();
        if (string.IsNullOrEmpty(model))
        {
            var modUrl = System.Text.RegularExpressions.Regex.Match(url, @"/models/([^:/?]+)");
            if (modUrl.Success) model = modUrl.Groups[1].Value.Trim();
        }

        string provider = url.Contains("groq.com", StringComparison.OrdinalIgnoreCase) ? "Groq"
            : url.Contains("openrouter.ai", StringComparison.OrdinalIgnoreCase) ? "OpenRouter"
            : url.Contains("openai.com", StringComparison.OrdinalIgnoreCase) ? "OpenAI"
            : url.Contains("googleapis.com", StringComparison.OrdinalIgnoreCase) ? "Gemini"
            : DetectProviderFromKey(key);

        return (provider, key, model, url, true);
    }

    public string DetectProviderFromKey(string apiKey)
    {
        var k = (apiKey ?? "").Trim();
        if (k.StartsWith("AQ.", StringComparison.Ordinal) || k.StartsWith("AIza", StringComparison.Ordinal)) return "Gemini";
        if (k.StartsWith("gsk_", StringComparison.Ordinal)) return "Groq";
        if (k.StartsWith("sk-or-", StringComparison.Ordinal)) return "OpenRouter";
        if (k.StartsWith("sk-", StringComparison.Ordinal)) return "OpenAI";
        return "Gemini";
    }

    private static int ScoreGeminiModel(string name)
    {
        var n = name.ToLowerInvariant();
        if (n == "gemini-3.5-flash-lite") return 1300;
        if (n.Contains("3.5-flash")) return 1250;
        if (n.Contains("3.8-flash")) return 1150;
        if (n.Contains("flash-lite") && !n.Contains("preview")) return 1050;
        if (n == "gemini-2.5-flash") return 1000;
        if (n == "gemini-2.5-flash-lite") return 950;
        if (n.Contains("flash") && !n.Contains("preview") && !n.Contains("exp")) return 850;
        if (n.Contains("gemini-4")) return 750;
        if (n.Contains("flash")) return 700;
        if (n.Contains("pro") && !n.Contains("preview")) return 600;
        return 300;
    }

    public async Task<(string DetectedProvider, List<string> Models, string BestModel, string Status)> DiscoverModelsForKeyAsync(string apiKey)
    {
        var key = (apiKey ?? "").Trim();
        if (string.IsNullOrWhiteSpace(key))
            return ("Gemini", new(), "", "Cole sua chave de API para detectar automaticamente o provedor e os modelos ativos.");

        var provider = DetectProviderFromKey(key);
        var models = new List<string>();

        try
        {
            if (provider == "Gemini")
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, "https://generativelanguage.googleapis.com/v1beta/models");
                req.Headers.Add("x-goog-api-key", key);
                using var resp = await Http.SendAsync(req);
                var json = await resp.Content.ReadAsStringAsync();

                if (resp.IsSuccessStatusCode)
                {
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("models", out var arr))
                    {
                        foreach (var m in arr.EnumerateArray())
                        {
                            var name = m.GetProperty("name").GetString()?.Replace("models/", "") ?? "";
                            if (!name.Contains("gemini", StringComparison.OrdinalIgnoreCase)) continue;
                            if (ExcludedGeminiTokens.Any(tok => name.Contains(tok, StringComparison.OrdinalIgnoreCase))) continue;
                            models.Add(name);
                        }
                    }
                }

                // Always include fast verified Interactions API models at the top
                foreach (var m in new[] { "gemini-3.5-flash-lite", "gemini-3.8-flash", "gemini-4-hydrogen" })
                {
                    if (!models.Contains(m, StringComparer.OrdinalIgnoreCase))
                        models.Insert(0, m);
                }

                models = models
                    .OrderByDescending(ScoreGeminiModel)
                    .ThenBy(m => m, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            else
            {
                string url = provider switch
                {
                    "Groq" => "https://api.groq.com/openai/v1/models",
                    "OpenRouter" => "https://openrouter.ai/api/v1/models",
                    _ => "https://api.openai.com/v1/models"
                };
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                using var resp = await Http.SendAsync(req);
                var json = await resp.Content.ReadAsStringAsync();
                if (!resp.IsSuccessStatusCode)
                    return (provider, models, "", $"Chave {provider} recusada ({(int)resp.StatusCode}).");

                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("data", out var arr))
                {
                    foreach (var m in arr.EnumerateArray())
                    {
                        var id = m.GetProperty("id").GetString() ?? "";
                        if (!string.IsNullOrWhiteSpace(id)) models.Add(id);
                    }
                }

                if (provider == "OpenAI")
                    models = models.Where(m => m.StartsWith("gpt-", StringComparison.OrdinalIgnoreCase) || m.StartsWith("o", StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(m => m.Contains("4o-mini") || m.Contains("4.1-mini") || m.Contains("5-mini"))
                        .Take(25).ToList();
                else if (provider == "Groq")
                    models = models.Where(m => m.Contains("llama", StringComparison.OrdinalIgnoreCase) || m.Contains("qwen", StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(m => m.Contains("70b")).Take(20).ToList();
                else
                    models = models.Take(30).ToList();
            }

            var best = models.FirstOrDefault() ?? "";
            return (provider, models, best, models.Count > 0
                ? $"✔ Chave {provider} pronta! {models.Count} modelos disponíveis. Selecionado: {best}"
                : $"Provedor detectado: {provider}. Digite o nome do modelo se desejar.");
        }
        catch (Exception ex)
        {
            return (provider, models, "", $"Erro ao validar chave ({provider}): {ex.Message}");
        }
    }

    /// <summary>
    /// Automatically probes candidate models with a tiny fast ping until one responds 200 OK,
    /// so laypeople NEVER have to manually choose or debug model names!
    /// </summary>
    public async Task<(bool Ok, string Provider, string WorkingModel, string Status)> AutoProbeWorkingModelAsync(
        string apiKey, IProgress<string>? progress = null)
    {
        var key = (apiKey ?? "").Trim();
        if (string.IsNullOrWhiteSpace(key))
            return (false, "Gemini", "", "Cole sua chave de API para conectar.");

        var provider = DetectProviderFromKey(key);
        progress?.Report($"Provedor identificado: {provider}. Buscando modelo ativo...");

        var (_, discovered, _, _) = await DiscoverModelsForKeyAsync(key);
        var candidates = new List<string>();
        if (provider == "Gemini")
        {
            foreach (var m in new[] { "gemini-3.5-flash-lite", "gemini-3.8-flash", "gemini-2.5-flash", "gemini-2.5-flash-lite" })
                if (!candidates.Contains(m, StringComparer.OrdinalIgnoreCase)) candidates.Add(m);
            foreach (var m in discovered)
                if (!candidates.Contains(m, StringComparer.OrdinalIgnoreCase)) candidates.Add(m);
        }
        else
        {
            candidates.AddRange(discovered.Take(4));
            if (candidates.Count == 0)
                candidates.Add(provider switch { "Groq" => "llama-3.3-70b-versatile", "OpenRouter" => "google/gemini-2.5-flash", _ => "gpt-4o-mini" });
        }

        foreach (var model in candidates.Take(5))
        {
            progress?.Report($"Testando automaticamente modelo {model}...");
            if (provider == "Gemini")
            {
                var (ok, _, code) = await CallGeminiInteractionsAsync(key, model, "Responda apenas OK.", "ping");
                if (ok)
                {
                    SaveConfig(new AiProviderConfig { Provider = provider, ApiKey = key, Model = model });
                    return (true, provider, model, $"✔ Conectado com sucesso ({provider} • {model})!");
                }
                if (code is 400 or 404)
                {
                    var (ok2, _, _) = await CallGeminiGenerateContentAsync(key, model, "Responda apenas OK.", "ping");
                    if (ok2)
                    {
                        SaveConfig(new AiProviderConfig { Provider = provider, ApiKey = key, Model = model });
                        return (true, provider, model, $"✔ Conectado com sucesso ({provider} • {model})!");
                    }
                }
            }
            else
            {
                var testCfg = new AiProviderConfig { Provider = provider, ApiKey = key, Model = model };
                var resp = await CallOpenAiCompatibleAsync(testCfg, "Responda apenas OK.", "ping");
                if (!resp.StartsWith("Erro da API"))
                {
                    SaveConfig(testCfg);
                    return (true, provider, model, $"✔ Conectado com sucesso ({provider} • {model})!");
                }
            }
        }

        return (false, provider, "", $"Não encontramos um modelo ativo para esta chave ({provider}). Verifique a chave ou tente outra.");
    }

    public string BuildDiagnosticContext(
        SystemOverviewModel? sys,
        LiveTelemetrySnapshot? snap,
        int driverErrors,
        int bsodCount,
        List<StressTestResult>? stressResults,
        List<string>? bsodMinidumps = null,
        List<EventLogIssue>? criticalEvents = null,
        List<BsodGuideEntry>? matchedGuides = null,
        List<DriverItem>? problemDrivers = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Você é o Assistente Técnico de IA integrado ao Nyshimura Diag.");
        sb.AppendLine("Responda sempre em Português do Brasil, de forma clara, objetiva e fácil de entender até para um usuário leigo.");
        sb.AppendLine("Leve em consideração TODOS os dados abaixo (peças, temperaturas, drivers, Telas Azuis, erros críticos do Windows e testes).");
        sb.AppendLine();
        sb.AppendLine("=== LINKS ÂNCORA & AUTOMAÇÃO DO NYSHIMURA DIAG ===");
        sb.AppendLine("O Nyshimura Diag possui várias sessões integradas. Sempre que a pergunta envolver algo que o software faz, inclua botões clicáveis (links âncora) no formato EXATO abaixo em uma linha própria:");
        sb.AppendLine("[[ACTION:Texto curto do botão|route=<Rota>|chave=valor|...]]");
        sb.AppendLine("Rotas disponíveis:");
        sb.AppendLine("- route=Overview (Visão Geral & Saúde do PC)");
        sb.AppendLine("- route=Sensors (Temperaturas & Sensores em tempo real)");
        sb.AppendLine("- route=Stress (Testes de Estresse de CPU, GPU e RAM)");
        sb.AppendLine("- route=Diagnostics (Bancada & Periféricos: teclado, tela/dead pixel, bateria, áudio, rede, eventos/BSOD)");
        sb.AppendLine("- route=Drivers (Drivers instalados, drivers com erro e backup de drivers)");
        sb.AppendLine("- route=Updates (Windows Update & Loja WinGet de programas)");
        sb.AppendLine("- route=Repair (Laudo Antes/Depois, SFC/DISM e Reparo do Windows)");
        sb.AppendLine("- route=Backup (Backup Inteligente, Restaurar Backup no Novo PC, Clonagem VSS e Pendrive Bootável)");
        sb.AppendLine("  Parâmetros especiais para route=Backup (o programa preenche TUDO automaticamente ao clicar!):");
        sb.AppendLine("  • tab=backup | restore | vss | usb");
        sb.AppendLine("  • preset=profile (todo o perfil: Desktop, Documentos, Downloads, Imagens, Vídeos, Músicas) | all (tudo) | rfb (Receita Federal) | appdata | browsers");
        sb.AppendLine("  • items=desktop,docs,downloads,pics,videos,music,chrome_bm,edge_bm,vscode,adobe (opcional, para itens específicos)");
        sb.AppendLine($"  • dest=<caminho completo> (ex: {Environment.GetFolderPath(Environment.SpecialFolder.Desktop)}\\MeuBackup ou %DESKTOP%\\Backup_Perfil)");
        sb.AppendLine("  • certs=true|false | wifi=true|false | drivers=true|false");
        sb.AppendLine("  • Para tab=restore, opcionalmente source=<caminho da pasta do backup>");
        sb.AppendLine($"Caminhos reais deste PC -> Perfil: {Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)} | Área de Trabalho: {Environment.GetFolderPath(Environment.SpecialFolder.Desktop)}");
        sb.AppendLine("Exemplo se o usuário pedir 'prepara o backup de todo o meu perfil na área de trabalho na pasta BackupPC':");
        sb.AppendLine($"[[ACTION:Preparar Backup do Perfil na Área de Trabalho|route=Backup|tab=backup|preset=profile|dest={Environment.GetFolderPath(Environment.SpecialFolder.Desktop)}\\BackupPC|certs=true|wifi=true|drivers=false]]");
        sb.AppendLine("Só emita [[ACTION:...]] quando fizer sentido para o pedido do usuário. Você pode incluir mais de um botão se houver múltiplas sessões úteis.");
        sb.AppendLine();
        sb.AppendLine("=== DADOS REAIS E COMPLETOS DO PC DO USUÁRIO ===");
        sb.AppendLine("REGRA DE PRECISÃO: Sempre use os dados EXATOS abaixo (Part Numbers, Números de Série, velocidades, interfaces, slots, MAC, SMART, BIOS). Nunca invente códigos ou especificações que não estejam listados.");
        if (sys != null)
        {
            sb.AppendLine($"Máquina: {sys.MachineName} | Usuário: {sys.UserName} | Tipo: {(sys.IsLaptop ? "Notebook" : "Desktop")}");
            sb.AppendLine($"SO: {sys.OsName} | Versão: {sys.OsVersion} | Arquitetura: {sys.OsArchitecture} | Uptime: {sys.Uptime.Days}d {sys.Uptime.Hours}h {sys.Uptime.Minutes}m");
            sb.AppendLine($"CPU: {sys.CpuName} ({sys.CpuCores}C/{sys.CpuThreads}T, Clock Máx: {sys.CpuMaxClockMhz} MHz)");
            sb.AppendLine($"Placa-Mãe: {sys.MotherboardManufacturer} {sys.MotherboardModel} | Serial: {(string.IsNullOrWhiteSpace(sys.MotherboardSerial) ? "N/D" : sys.MotherboardSerial)} | BIOS: {sys.BiosVersion} (Data: {(string.IsNullOrWhiteSpace(sys.BiosDate) ? "N/D" : sys.BiosDate)})");

            int freeSlots = Math.Max(0, sys.TotalMemorySlots - sys.UsedMemorySlots);
            sb.AppendLine($"RAM Total: {sys.TotalRamGb:F1} GB (Disponível: {sys.AvailableRamGb:F1} GB) | Slots: {sys.UsedMemorySlots}/{sys.TotalMemorySlots} usados ({freeSlots} livre(s))");
            if (sys.RamModules.Count > 0)
            {
                sb.AppendLine("Pentes de Memória RAM instalados:");
                for (int i = 0; i < sys.RamModules.Count; i++)
                {
                    var r = sys.RamModules[i];
                    sb.AppendLine($"  - Pente #{i + 1} [{r.BankLabel} / {r.DeviceLocator}]: {r.CapacityGb:F1} GB {r.MemoryType} @ {r.SpeedMhz} MHz | Fabricante: {(string.IsNullOrWhiteSpace(r.Manufacturer) ? "N/D" : r.Manufacturer)} | Modelo/PartNumber: {(string.IsNullOrWhiteSpace(r.PartNumber) ? "N/D" : r.PartNumber)} | Serial: {(string.IsNullOrWhiteSpace(r.SerialNumber) ? "N/D" : r.SerialNumber)}");
                }
            }

            foreach (var g in sys.Gpus)
                sb.AppendLine($"GPU: {g.Name} | VRAM: {g.VramGb:F1} GB | Driver: {g.DriverVersion} | Resolução: {g.Resolution}");

            if (sys.StorageDrives.Count > 0)
            {
                sb.AppendLine("Armazenamento (SSDs / HDs):");
                foreach (var d in sys.StorageDrives)
                {
                    var extra = new List<string>();
                    if (d.DataWrittenTb.HasValue) extra.Add($"Escrito: {d.DataWrittenTb.Value:F2} TB");
                    if (d.PowerOnHours.HasValue) extra.Add($"Horas ligado: {d.PowerOnHours.Value}h");
                    if (d.ReallocatedSectors.HasValue) extra.Add($"Setores realocados: {d.ReallocatedSectors.Value}");
                    var extraStr = extra.Count > 0 ? " | " + string.Join(" | ", extra) : "";
                    sb.AppendLine($"  - Disco #{d.Index}: {d.Model} ({d.MediaType}, {d.InterfaceType}, {d.SizeGb:F0} GB) | Serial: {(string.IsNullOrWhiteSpace(d.SerialNumber) ? "N/D" : d.SerialNumber)} | Saúde: {d.HealthPercent}% ({d.Status}) | Temp: {d.TemperatureC?.ToString("F0") ?? "N/D"}°C{extraStr}");
                }
            }

            if (sys.Battery != null)
            {
                var b = sys.Battery;
                sb.AppendLine($"Bateria: {b.Name} | Carga: {b.ChargePercent}% ({b.Status}) | Saúde: {b.HealthPercent:F0}% (Desgaste: {b.WearLevelPercent:F0}%) | Capacidade Original: {b.DesignCapacityMwh:F0} mWh | Capacidade Atual: {b.FullChargeCapacityMwh:F0} mWh");
            }

            if (sys.NetworkAdapters.Count > 0)
            {
                sb.AppendLine("Adaptadores de Rede:");
                foreach (var n in sys.NetworkAdapters.Take(6))
                    sb.AppendLine($"  - {n.Name} | Status: {(n.IsUp ? "Ativo" : "Inativo")} | Velocidade: {n.SpeedLabel} | IP: {n.IpAddress} | MAC: {(string.IsNullOrWhiteSpace(n.MacAddress) ? "N/D" : n.MacAddress)}");
            }

            if (sys.Peripherals.Count > 0)
            {
                sb.AppendLine("Periféricos detectados:");
                foreach (var p in sys.Peripherals.Take(12))
                    sb.AppendLine($"  - [{p.Category}] {p.Name}{(string.IsNullOrWhiteSpace(p.Manufacturer) ? "" : $" ({p.Manufacturer})")}");
            }

            sb.AppendLine($"Saúde Geral: {sys.HealthScore}/100 ({sys.HealthStatusLabel})");
            if (sys.Alerts.Count > 0)
            {
                sb.AppendLine("Alertas de Saúde detectados:");
                foreach (var a in sys.Alerts)
                    sb.AppendLine($"  - [{a.Severity}] {a.Title}: {a.Description}");
            }
        }
        if (snap != null)
        {
            sb.AppendLine($"Sensores Agora -> CPU Temp: {snap.CpuTempC?.ToString("F1") ?? "N/D"}°C | CPU Carga: {snap.CpuLoadPercent?.ToString("F0") ?? "N/D"}% | GPU Temp: {snap.GpuTempC?.ToString("F1") ?? "N/D"}°C | GPU Carga: {snap.GpuLoadPercent?.ToString("F0") ?? "N/D"}% | RAM Uso: {snap.RamLoadPercent?.ToString("F0") ?? "N/D"}% | Disco Temp: {snap.MaxStorageTempC?.ToString("F0") ?? "N/D"}°C");
            var fansAndPower = snap.Groups
                .SelectMany(g => g.Sensors.Select(s => (Group: g.Name, Sensor: s)))
                .Where(x => x.Sensor.SensorType is "Fan" or "Power" or "Temperature" && x.Sensor.Value > 0)
                .Take(16)
                .ToList();
            if (fansAndPower.Count > 0)
            {
                sb.AppendLine("Leituras detalhadas de sensores (Temp/Fan/Power):");
                foreach (var fp in fansAndPower)
                    sb.AppendLine($"  - {fp.Group} / {fp.Sensor.Name}: {fp.Sensor.FormattedValue}");
            }
        }
        sb.AppendLine($"Drivers com erro: {driverErrors} | Telas Azuis (Minidumps): {bsodCount}");

        if (problemDrivers is { Count: > 0 })
        {
            sb.AppendLine("Dispositivos com erro de driver:");
            foreach (var pd in problemDrivers.Take(8))
                sb.AppendLine($"- {pd.DeviceName} ({pd.DeviceClass}, Erro {pd.ErrorCode})");
        }

        if (bsodMinidumps is { Count: > 0 })
            sb.AppendLine("Arquivos Minidump (Telas Azuis): " + string.Join(", ", bsodMinidumps.Take(8)));

        if (matchedGuides is { Count: > 0 })
        {
            sb.AppendLine("Erros/BSODs reconhecidos automaticamente:");
            foreach (var g in matchedGuides.Take(6))
                sb.AppendLine($"- {g.Code} ({g.HexCode}): {g.PlainCause}");
        }

        if (criticalEvents is { Count: > 0 })
        {
            sb.AppendLine("Últimos erros críticos do Event Viewer do Windows:");
            foreach (var ev in criticalEvents.Take(8))
                sb.AppendLine($"- [{ev.TimeCreated:dd/MM HH:mm}] {ev.Source} (ID {ev.EventId}): {ev.Message}");
        }

        if (stressResults is { Count: > 0 })
        {
            sb.AppendLine("Testes de estresse executados:");
            foreach (var r in stressResults)
                sb.AppendLine($"- {r.TestType}: {(r.Passed ? "APROVADO" : "ALERTA")} — {r.Summary}");
        }
        return sb.ToString();
    }

    private static int EstimateTokens(string? text) =>
        string.IsNullOrEmpty(text) ? 0 : Math.Max(1, text.Length / 4);

    private static int ExtractRetryAfterSeconds(HttpResponseMessage resp, string body)
    {
        try
        {
            if (resp.Headers.RetryAfter?.Delta is TimeSpan delta && delta.TotalSeconds > 0)
                return Math.Clamp((int)Math.Ceiling(delta.TotalSeconds), 5, 300);

            var m = System.Text.RegularExpressions.Regex.Match(body ?? "", @"""retryDelay""\s*:\s*""(\d+)s""", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (m.Success && int.TryParse(m.Groups[1].Value, out var secs) && secs > 0)
                return Math.Clamp(secs, 5, 300);
        }
        catch { }
        return 60;
    }

    private static (int PromptTokens, int OutputTokens) ExtractGeminiTokens(string body, string fallbackPrompt, string fallbackOutput)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.TryGetProperty("usageMetadata", out var um))
            {
                int p = um.TryGetProperty("promptTokenCount", out var pt) ? pt.GetInt32() : 0;
                int o = um.TryGetProperty("candidatesTokenCount", out var ot) ? ot.GetInt32() : 0;
                if (p > 0 || o > 0) return (p, o);
            }
            if (root.TryGetProperty("usage", out var u))
            {
                int p = u.TryGetProperty("total_input_tokens", out var pt) ? pt.GetInt32()
                      : (u.TryGetProperty("input_tokens", out var pt2) ? pt2.GetInt32() : 0);
                int o = u.TryGetProperty("total_output_tokens", out var ot) ? ot.GetInt32()
                      : (u.TryGetProperty("output_tokens", out var ot2) ? ot2.GetInt32() : 0);
                if (p > 0 || o > 0) return (p, o);
            }
        }
        catch { }
        return (EstimateTokens(fallbackPrompt), EstimateTokens(fallbackOutput));
    }

    public async Task<string> AskAsync(AiProviderConfig config, string systemContext, string userQuestion, IProgress<string>? progress = null)
    {
        if (string.IsNullOrWhiteSpace(config.ApiKey))
            return "Por favor, cole sua chave de API nas configurações acima para conversar com a IA.";

        config.Provider = DetectProviderFromKey(config.ApiKey);
        bool isPing = userQuestion.Trim().Equals("ping", StringComparison.OrdinalIgnoreCase);

        try
        {
            if (config.Provider.Equals("Gemini", StringComparison.OrdinalIgnoreCase))
            {
                var candidates = new List<string>();
                if (!string.IsNullOrWhiteSpace(config.Model))
                    candidates.Add(config.Model.Trim());

                foreach (var m in new[] { "gemini-3.5-flash-lite", "gemini-3.8-flash", "gemini-2.5-flash", "gemini-2.5-flash-lite" })
                    if (!candidates.Contains(m, StringComparer.OrdinalIgnoreCase)) candidates.Add(m);

                string primaryError = "";
                int primaryStatus = 0;
                bool sawRateLimit = false;
                int retryAfterSec = 60;
                bool sawTimeout = false;
                string lastError = "";

                foreach (var candidate in candidates.Take(5))
                {
                    progress?.Report($"Consultando Gemini ({candidate})...");
                    var (ok, text, statusCode, pTok, oTok, retrySec) = await CallGeminiInteractionsDetailedAsync(config.ApiKey, candidate, systemContext, userQuestion);
                    if (ok)
                    {
                        if (config.Model != candidate)
                        {
                            config.Model = candidate;
                            SaveConfig(config);
                        }
                        if (!isPing)
                            RecordRequestUsage("Gemini", pTok, oTok, rateLimited: false, retrySeconds: 0);
                        return text;
                    }

                    if (statusCode == 429) { sawRateLimit = true; retryAfterSec = Math.Min(retryAfterSec, retrySec); }
                    if (statusCode == 408) sawTimeout = true;

                    // Fallback to classic generateContent if Interactions returns 404/400 on older models
                    if (statusCode is 400 or 404)
                    {
                        progress?.Report($"Tentando endpoint padrão Gemini para {candidate}...");
                        var (ok2, text2, code2, pTok2, oTok2, retrySec2) = await CallGeminiGenerateContentDetailedAsync(config.ApiKey, candidate, systemContext, userQuestion);
                        if (ok2)
                        {
                            if (config.Model != candidate) { config.Model = candidate; SaveConfig(config); }
                            if (!isPing)
                                RecordRequestUsage("Gemini", pTok2, oTok2, rateLimited: false, retrySeconds: 0);
                            return text2;
                        }
                        if (code2 == 429) { sawRateLimit = true; retryAfterSec = Math.Min(retryAfterSec, retrySec2); }
                        if (primaryStatus == 0) { primaryStatus = code2; primaryError = text2; }
                        lastError = text2;
                        if (code2 is not (403 or 404 or 408 or 429 or 500 or 502 or 503 or 504)) return text2;
                    }
                    else
                    {
                        if (primaryStatus == 0) { primaryStatus = statusCode; primaryError = text; }
                        lastError = text;
                        if (statusCode is not (403 or 404 or 408 or 429 or 500 or 502 or 503 or 504)) return text;
                    }
                }

                if (sawRateLimit)
                {
                    if (!isPing)
                        RecordRequestUsage("Gemini", EstimateTokens(systemContext + userQuestion), 0, rateLimited: true, retrySeconds: retryAfterSec);
                    return $"⏳ **Limite temporário da chave gratuita do Gemini atingido (HTTP 429).**\n\n" +
                           $"- O **termômetro acima** mostra a contagem regressiva de resfriamento (~{retryAfterSec}s).\n" +
                           "- No plano gratuito do Google AI Studio existe um limite de perguntas por minuto (RPM) e por dia (RPD) — isso é normal da chave gratuita, não é defeito no programa.\n" +
                           "- **Aguarde o termômetro ficar verde** e tente novamente (ou use uma chave gratuita do **Groq**).";
                }

                if (sawTimeout)
                    return "⏱️ **A API do Gemini demorou para responder (timeout).**\n\nTente enviar sua pergunta novamente em alguns instantes.";

                var displayError = !string.IsNullOrWhiteSpace(primaryError) ? primaryError : lastError;
                return $"Não foi possível obter resposta da API Gemini ({displayError}).";
            }

            progress?.Report($"Enviando diagnóstico para {config.Provider} ({config.Model})...");
            var openAiResp = await CallOpenAiCompatibleAsync(config, systemContext, userQuestion);
            if (!isPing)
            {
                bool is429 = openAiResp.Contains("(429)");
                RecordRequestUsage(config.Provider, EstimateTokens(systemContext + userQuestion), is429 ? 0 : EstimateTokens(openAiResp), is429, is429 ? 60 : 0);
            }
            return openAiResp;
        }
        catch (Exception ex)
        {
            return $"Erro ao consultar a IA ({config.Provider}): {ex.Message}";
        }
    }

    private static async Task<(bool Ok, string Text, int StatusCode)> CallGeminiInteractionsAsync(string apiKey, string model, string systemContext, string userQuestion)
    {
        var r = await CallGeminiInteractionsDetailedAsync(apiKey, model, systemContext, userQuestion);
        return (r.Ok, r.Text, r.StatusCode);
    }

    /// <summary>
    /// Official Google Gemini Interactions API (POST /v1beta/interactions with x-goog-api-key header).
    /// Supports both AQ.* and AIza* keys and modern models like gemini-4-hydrogen and gemini-3.8-flash.
    /// </summary>
    private static async Task<(bool Ok, string Text, int StatusCode, int PromptTokens, int OutputTokens, int RetryAfterSec)> CallGeminiInteractionsDetailedAsync(string apiKey, string model, string systemContext, string userQuestion)
    {
        var fullInput = $"{systemContext}\n\nPERGUNTA DO USUÁRIO:\n{userQuestion}";
        var payload = new
        {
            model,
            input = fullInput
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, "https://generativelanguage.googleapis.com/v1beta/interactions")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        req.Headers.Add("x-goog-api-key", apiKey.Trim());

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        try
        {
            using var resp = await Http.SendAsync(req, cts.Token);
            var body = await resp.Content.ReadAsStringAsync(cts.Token);
            if (!resp.IsSuccessStatusCode)
            {
                int retry = (int)resp.StatusCode == 429 ? ExtractRetryAfterSeconds(resp, body) : 60;
                return (false, $"Gemini '{model}' retornou HTTP {(int)resp.StatusCode}.", (int)resp.StatusCode, 0, 0, retry);
            }

            var extracted = ExtractTextFromInteractionsJson(body) ?? "Sem resposta da IA.";
            var (pTok, oTok) = ExtractGeminiTokens(body, fullInput, extracted);
            return (!string.IsNullOrWhiteSpace(extracted), extracted, 200, pTok, oTok, 0);
        }
        catch (TaskCanceledException)
        {
            return (false, $"Modelo '{model}' demorou mais de 45s (timeout).", 408, 0, 0, 0);
        }
    }

    private static string? ExtractTextFromInteractionsJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var sb = new StringBuilder();

        // Format A: outputs[].text
        if (root.TryGetProperty("outputs", out var outputs) && outputs.ValueKind == JsonValueKind.Array)
        {
            foreach (var o in outputs.EnumerateArray())
            {
                if (o.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String)
                    sb.AppendLine(t.GetString());
            }
        }

        // Format B: steps[].content[].text
        if (sb.Length == 0 && root.TryGetProperty("steps", out var steps) && steps.ValueKind == JsonValueKind.Array)
        {
            foreach (var step in steps.EnumerateArray())
            {
                if (step.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
                {
                    foreach (var blk in content.EnumerateArray())
                    {
                        if (blk.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String)
                            sb.Append(t.GetString());
                    }
                }
            }
        }

        return sb.Length > 0 ? sb.ToString().Trim() : null;
    }

    private static async Task<(bool Ok, string Text, int StatusCode)> CallGeminiGenerateContentAsync(string apiKey, string model, string systemContext, string userQuestion)
    {
        var r = await CallGeminiGenerateContentDetailedAsync(apiKey, model, systemContext, userQuestion);
        return (r.Ok, r.Text, r.StatusCode);
    }

    private static async Task<(bool Ok, string Text, int StatusCode, int PromptTokens, int OutputTokens, int RetryAfterSec)> CallGeminiGenerateContentDetailedAsync(string apiKey, string model, string systemContext, string userQuestion)
    {
        var url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent";
        var fullInput = $"{systemContext}\n\nPERGUNTA DO USUÁRIO:\n{userQuestion}";
        var payload = new
        {
            contents = new[]
            {
                new { parts = new[] { new { text = fullInput } } }
            },
            generationConfig = new { maxOutputTokens = 1024 }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        req.Headers.Add("x-goog-api-key", apiKey.Trim());

        using var resp = await Http.SendAsync(req);
        var body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
        {
            int retry = (int)resp.StatusCode == 429 ? ExtractRetryAfterSeconds(resp, body) : 60;
            return (false, $"Modelo '{model}' indisponível ({(int)resp.StatusCode}).", (int)resp.StatusCode, 0, 0, retry);
        }

        using var doc = JsonDocument.Parse(body);
        var text = doc.RootElement
            .GetProperty("candidates")[0]
            .GetProperty("content")
            .GetProperty("parts")[0]
            .GetProperty("text")
            .GetString() ?? "Sem resposta da IA.";
        var (pTok, oTok) = ExtractGeminiTokens(body, fullInput, text);
        return (true, text, 200, pTok, oTok, 0);
    }

    private static async Task<string> CallOpenAiCompatibleAsync(AiProviderConfig cfg, string systemContext, string userQuestion)
    {
        string url = cfg.Provider switch
        {
            "Groq" => "https://api.groq.com/openai/v1/chat/completions",
            "OpenRouter" => "https://openrouter.ai/api/v1/chat/completions",
            _ => "https://api.openai.com/v1/chat/completions"
        };

        string model = string.IsNullOrWhiteSpace(cfg.Model)
            ? cfg.Provider switch { "Groq" => "llama-3.3-70b-versatile", "OpenRouter" => "google/gemini-2.5-flash", _ => "gpt-4o-mini" }
            : cfg.Model.Trim();

        var payload = new
        {
            model,
            messages = new[]
            {
                new { role = "system", content = systemContext },
                new { role = "user", content = userQuestion }
            }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.ApiKey.Trim());

        using var resp = await Http.SendAsync(req);
        var body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
            return $"Erro da API {cfg.Provider} ({(int)resp.StatusCode}): verifique sua chave ou limite de uso.";

        using var doc = JsonDocument.Parse(body);
        return doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString() ?? "Sem resposta da IA.";
    }

    private static readonly System.Text.RegularExpressions.Regex ActionTagRegex =
        new(@"\[\[ACTION:([^\]]+)\]\]", System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>
    /// Extracts [[ACTION:Label|route=...|key=value]] tags from an AI response so the UI
    /// can render clickable anchor/prefill buttons cleanly.
    /// </summary>
    public static (string CleanMarkdown, List<AiActionLink> Actions) ParseActionLinks(string markdown)
    {
        var actions = new List<AiActionLink>();
        if (string.IsNullOrWhiteSpace(markdown))
            return ("", actions);

        var cleaned = ActionTagRegex.Replace(markdown, m =>
        {
            var inner = m.Groups[1].Value.Trim();
            var parts = inner.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length < 2) return "";

            var link = new AiActionLink { Label = parts[0].Trim() };
            for (int i = 1; i < parts.Length; i++)
            {
                var eq = parts[i].IndexOf('=');
                if (eq <= 0) continue;
                var key = parts[i][..eq].Trim();
                var val = parts[i][(eq + 1)..].Trim();
                if (key.Equals("route", StringComparison.OrdinalIgnoreCase))
                    link.Route = val;
                else
                    link.Params[key] = val;
            }

            if (!string.IsNullOrWhiteSpace(link.Route))
                actions.Add(link);
            return "";
        });

        return (cleaned.Trim(), actions);
    }
}
