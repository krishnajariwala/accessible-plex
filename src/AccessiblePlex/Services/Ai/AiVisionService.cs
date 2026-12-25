using System.Net.Http;
using System.Text;
using System.Text.Json;
using AccessiblePlex.Models;
using AccessiblePlex.Services.Security;

namespace AccessiblePlex.Services.Ai;

public sealed class AiVisionService
{
    private readonly HttpClient _httpClient;
    private readonly SettingsService _settingsService;
    private readonly SecureCredentialStore _credentialStore;
    private readonly LocalAiServerService _localServer;

    public AiVisionService(
        HttpClient httpClient,
        SettingsService settingsService,
        SecureCredentialStore credentialStore,
        LocalAiServerService localServer)
    {
        _httpClient = httpClient;
        _settingsService = settingsService;
        _credentialStore = credentialStore;
        _localServer = localServer;
    }

    public async Task<string?> DescribeFrameAsync(
        byte[] jpegBytes,
        string mediaTitle,
        IReadOnlyList<string> recentDescriptions,
        bool isContinuous,
        CancellationToken ct = default)
    {
        var settings = _settingsService.Current;
        var creds = _credentialStore.Load();
        var prompt = BuildPrompt(mediaTitle, recentDescriptions, isContinuous);
        var base64 = Convert.ToBase64String(jpegBytes);

        return settings.AiProvider switch
        {
            AiDescriptionProvider.GoogleGemini => await CallGeminiAsync(settings.GeminiModel, creds?.GeminiApiKey, base64, prompt, ct),
            AiDescriptionProvider.AnthropicClaude => await CallClaudeAsync(settings.ClaudeModel, creds?.ClaudeApiKey, base64, prompt, ct),
            AiDescriptionProvider.OpenAiGpt => await CallOpenAiAsync("https://api.openai.com/v1/chat/completions", settings.OpenAiModel, creds?.OpenAiApiKey, base64, prompt, ct),
            _ => await CallLocalAsync(settings.LocalAiModelPreset, base64, prompt, ct)
        };
    }

    public static string BuildPrompt(string mediaTitle, IReadOnlyList<string> recentDescriptions, bool isContinuous)
    {
        var sb = new StringBuilder();
        sb.Append($"You are a concise, natural audio describer for blind viewers watching \"{mediaTitle}\". ");
        sb.Append(isContinuous
            ? "Describe ONLY the key new visual action, character expressions, setting changes, or readable on-screen text in 1 short present-tense sentence (under 20 words). Do not say 'In this image' or 'The screen shows'. "
            : "Describe what is happening in this scene concisely in 1 to 2 present-tense sentences, including key visual details and any readable on-screen text. Do not say 'In this image'. ");

        if (recentDescriptions.Count > 0)
        {
            sb.Append($"Previously described (do not repeat): {string.Join(" | ", recentDescriptions.TakeLast(3))}");
        }
        return sb.ToString();
    }

    private async Task<string?> CallLocalAsync(string preset, string base64Jpeg, string prompt, CancellationToken ct)
    {
        var endpoint = await _localServer.EnsureStartedAsync(preset, ct);
        if (endpoint is null)
        {
            throw new InvalidOperationException("Built-in local AI engine or model files were not found.");
        }
        return await CallOpenAiAsync(endpoint, "local", apiKey: null, base64Jpeg, prompt, ct);
    }

    private async Task<string?> CallOpenAiAsync(string url, string model, string? apiKey, string base64Jpeg, string prompt, CancellationToken ct)
    {
        if (url.Contains("api.openai.com", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException("OpenAI API key is missing. Add it in Settings → Audio Description & AI.");
        }

        var payload = BuildOpenAiPayloadJson(model, base64Jpeg, prompt);
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            req.Headers.TryAddWithoutValidation("Authorization", $"Bearer {apiKey}");
        }

        using var resp = await _httpClient.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"AI request failed (HTTP {(int)resp.StatusCode}).");
        }
        return ParseOpenAiResponse(body);
    }

    private async Task<string?> CallGeminiAsync(string model, string? apiKey, string base64Jpeg, string prompt, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException("Gemini API key is missing. Add it in Settings → Audio Description & AI.");
        }

        var url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent";
        var payload = BuildGeminiPayloadJson(base64Jpeg, prompt);
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        // API key sent strictly in HTTP header (never in query string).
        req.Headers.TryAddWithoutValidation("x-goog-api-key", apiKey);

        using var resp = await _httpClient.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Gemini request failed (HTTP {(int)resp.StatusCode}).");
        }
        return ParseGeminiResponse(body);
    }

    private async Task<string?> CallClaudeAsync(string model, string? apiKey, string base64Jpeg, string prompt, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException("Claude API key is missing. Add it in Settings → Audio Description & AI.");
        }

        var payload = BuildClaudePayloadJson(model, base64Jpeg, prompt);
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        req.Headers.TryAddWithoutValidation("x-api-key", apiKey);
        req.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");

        using var resp = await _httpClient.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Claude request failed (HTTP {(int)resp.StatusCode}).");
        }
        return ParseClaudeResponse(body);
    }

    public static string BuildOpenAiPayloadJson(string model, string base64Jpeg, string prompt)
        => JsonSerializer.Serialize(new
        {
            model,
            max_tokens = 90,
            temperature = 0.25,
            messages = new[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "text", text = prompt },
                        new { type = "image_url", image_url = new { url = $"data:image/jpeg;base64,{base64Jpeg}" } }
                    }
                }
            }
        });

    public static string BuildGeminiPayloadJson(string base64Jpeg, string prompt)
        => JsonSerializer.Serialize(new
        {
            contents = new[]
            {
                new
                {
                    parts = new object[]
                    {
                        new { text = prompt },
                        new { inline_data = new { mime_type = "image/jpeg", data = base64Jpeg } }
                    }
                }
            },
            generationConfig = new { maxOutputTokens = 90, temperature = 0.25 }
        });

    public static string BuildClaudePayloadJson(string model, string base64Jpeg, string prompt)
        => JsonSerializer.Serialize(new
        {
            model,
            max_tokens = 90,
            messages = new[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "image", source = new { type = "base64", media_type = "image/jpeg", data = base64Jpeg } },
                        new { type = "text", text = prompt }
                    }
                }
            }
        });

    public static string? ParseOpenAiResponse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()?.Trim();
    }

    public static string? ParseGeminiResponse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("candidates")[0].GetProperty("content").GetProperty("parts")[0].GetProperty("text").GetString()?.Trim();
    }

    public static string? ParseClaudeResponse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("content")[0].GetProperty("text").GetString()?.Trim();
    }
}
