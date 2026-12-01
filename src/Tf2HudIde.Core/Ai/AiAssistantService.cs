using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Tf2HudIde.Core.Ai;

public sealed record AiChatTurn(string Role, string Content);

public sealed record AiHudContextSnapshot(
    string ProjectName,
    string ModeName,
    string ActiveFileRelative,
    string? SelectedControlKey,
    string? SelectedControlFriendlyName,
    IReadOnlyDictionary<string, string> KeyColorTokens,
    string? PrimaryFont,
    string? ActiveFileSnippet
);

public sealed record AiProposedAction(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("targetFile")] string? TargetFile = null,
    [property: JsonPropertyName("controlKey")] string? ControlKey = null,
    [property: JsonPropertyName("deltaX")] double? DeltaX = null,
    [property: JsonPropertyName("deltaY")] double? DeltaY = null,
    [property: JsonPropertyName("xpos")] string? XPos = null,
    [property: JsonPropertyName("ypos")] string? YPos = null,
    [property: JsonPropertyName("scaleRatio")] double? ScaleRatio = null,
    [property: JsonPropertyName("colorToken")] string? ColorToken = null,
    [property: JsonPropertyName("rgba")] string? Rgba = null,
    [property: JsonPropertyName("fontFamily")] string? FontFamily = null,
    [property: JsonPropertyName("propertyKey")] string? PropertyKey = null,
    [property: JsonPropertyName("propertyValue")] string? PropertyValue = null,
    [property: JsonPropertyName("summary")] string? Summary = null
);

public sealed record AiChatResponse(
    string ReplyText,
    IReadOnlyList<AiProposedAction> ProposedActions
);

/// <summary>
/// Provider-agnostic BYOK AI client supporting Google Gemini, OpenAI-compatible endpoints
/// (OpenAI, OpenRouter, Groq, Ollama local) and Anthropic Claude over pure .NET HttpClient.
/// </summary>
public static partial class AiAssistantService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    [GeneratedRegex(@"```(?:hud-actions|json)\s*([\s\S]*?)```", RegexOptions.IgnoreCase)]
    private static partial Regex ActionBlockRegex();

    [GeneratedRegex(@"models/([A-Za-z0-9._-]+)", RegexOptions.IgnoreCase)]
    private static partial Regex SuggestedModelRegex();

    public static string BuildSystemPrompt(AiHudContextSnapshot ctx)
    {
        var colorsList = string.Join(", ", ctx.KeyColorTokens.Select(kv => $"{kv.Key}=\"{kv.Value}\""));
        return $$"""
Eres el Asistente IA integrado en TF2 HUD Studio (editor visual/VDF de HUDs de Team Fortress 2 basados en ToonHUD, lienzo virtual 480p: 853x480 en 16:9).
Responde siempre en español de forma clara y breve.

CONTEXTO DEL HUD ACTUAL:
- Proyecto: {{ctx.ProjectName}} (Modo: {{ctx.ModeName}})
- Vista / Archivo activo: {{ctx.ActiveFileRelative}}
- Elemento seleccionado: {{ctx.SelectedControlKey ?? "(ninguno)"}} ({{ctx.SelectedControlFriendlyName ?? ""}})
- Fuente primaria: {{ctx.PrimaryFont ?? "(desconocida)"}}
- Tokens de color actuales: {{colorsList}}

{{(string.IsNullOrWhiteSpace(ctx.ActiveFileSnippet) ? string.Empty : $"EXTRACTO DEL ARCHIVO ACTIVO:\n{ctx.ActiveFileSnippet}")}}

Cuando el usuario pida modificar el HUD (mover elementos, cambiar colores, tamaño, fuente o propiedades VDF), incluye al final un bloque exactamente con el formato:
```hud-actions
[
  { "type": "move_group", "targetFile": "resource/ui/hudplayerhealth.res", "controlKey": "G_PlayerStatusHealthValue", "xpos": "c-62", "ypos": "c+40", "summary": "Mover vida al centro" },
  { "type": "scale_group", "targetFile": "resource/ui/hudplayerhealth.res", "controlKey": "G_PlayerStatusHealthValue", "scaleRatio": 1.15, "summary": "Agrandar vida +15%" },
  { "type": "set_color_token", "colorToken": "G_Highlight", "rgba": "0 212 255 255", "summary": "Color principal cian" },
  { "type": "set_primary_font", "fontFamily": "Montserrat", "summary": "Cambiar fuente a Montserrat" },
  { "type": "set_control_property", "targetFile": "resource/ui/huddamageaccount.res", "controlKey": "DamageAccountValue", "propertyKey": "fgcolor", "propertyValue": "G_Hit", "summary": "Usar G_Hit en daño" }
]
```
Usa solo las claves necesarias en cada acción. Si el usuario solo hace una pregunta teórica, no incluyas ```hud-actions.
""";
    }

    public static IReadOnlyList<AiProposedAction> ParseProposedActions(string replyText)
    {
        if (string.IsNullOrWhiteSpace(replyText)) return [];
        var matches = ActionBlockRegex().Matches(replyText);
        var actions = new List<AiProposedAction>();

        foreach (Match m in matches)
        {
            var rawJson = m.Groups[1].Value.Trim();
            try
            {
                var parsed = JsonSerializer.Deserialize<List<AiProposedAction>>(rawJson, JsonOptions);
                if (parsed != null)
                {
                    actions.AddRange(parsed.Where(a => !string.IsNullOrWhiteSpace(a.Type)));
                }
            }
            catch
            {
                // Ignore malformed optional block
            }
        }

        return actions;
    }

    public static async Task<AiChatResponse> SendChatAsync(
        AiSettings settings,
        IReadOnlyList<AiChatTurn> history,
        AiHudContextSnapshot context,
        HttpMessageInvoker? httpOverride = null,
        CancellationToken ct = default)
    {
        bool requiresKey = settings.Provider != AiProviderKind.OllamaLocal;
        if (requiresKey && string.IsNullOrWhiteSpace(settings.ApiKey))
            throw new InvalidOperationException("Configura primero tu API Key personal en el icono de engranaje del Chat IA.");

        if (!Uri.TryCreate(settings.EndpointUrl?.Trim(), UriKind.Absolute, out var parsedUri) ||
            (parsedUri.Scheme != Uri.UriSchemeHttp && parsedUri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("La Endpoint URL configurada debe iniciar con http:// o https://.");

        using var ownedClient = httpOverride == null ? new HttpClient { Timeout = TimeSpan.FromSeconds(60) } : null;
        var invoker = httpOverride ?? ownedClient!;

        string systemPrompt = BuildSystemPrompt(context);
        string rawReply = settings.Provider switch
        {
            AiProviderKind.GoogleGemini => await SendGeminiAsync(invoker, settings, systemPrompt, history, ct),
            AiProviderKind.AnthropicClaude => await SendAnthropicAsync(invoker, settings, systemPrompt, history, ct),
            _ => await SendOpenAiCompatibleAsync(invoker, settings, systemPrompt, history, ct)
        };

        var actions = ParseProposedActions(rawReply);
        return new AiChatResponse(rawReply.Trim(), actions);
    }

    private static async Task<string> SendOpenAiCompatibleAsync(
        HttpMessageInvoker client,
        AiSettings settings,
        string systemPrompt,
        IReadOnlyList<AiChatTurn> history,
        CancellationToken ct)
    {
        var messages = new List<object> { new { role = "system", content = systemPrompt } };
        foreach (var turn in history.TakeLast(12))
            messages.Add(new { role = turn.Role.Equals("assistant", StringComparison.OrdinalIgnoreCase) ? "assistant" : "user", content = turn.Content });

        var payload = new
        {
            model = string.IsNullOrWhiteSpace(settings.ModelName) ? "gpt-4o-mini" : settings.ModelName.Trim(),
            messages,
            temperature = 0.25
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, settings.EndpointUrl.Trim());
        if (!string.IsNullOrWhiteSpace(settings.ApiKey))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey.Trim());
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var resp = await client.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"Error proveedor ({(int)resp.StatusCode}): {TruncateError(body)}");

        using var doc = JsonDocument.Parse(body);
        return doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString() ?? string.Empty;
    }

    private static async Task<string> SendGeminiAsync(
        HttpMessageInvoker client,
        AiSettings settings,
        string systemPrompt,
        IReadOnlyList<AiChatTurn> history,
        CancellationToken ct)
    {
        var baseUrl = settings.EndpointUrl.Trim().TrimEnd('/');
        var model = NormalizeGeminiModel(settings.ModelName);

        var contents = history.TakeLast(12).Select(t => new
        {
            role = t.Role.Equals("assistant", StringComparison.OrdinalIgnoreCase) ? "model" : "user",
            parts = new[] { new { text = t.Content } }
        }).ToArray();

        var payloadJson = JsonSerializer.Serialize(new
        {
            systemInstruction = new { parts = new[] { new { text = systemPrompt } } },
            contents,
            generationConfig = new { temperature = 0.25 }
        });

        var (status, body) = await PostGeminiAsync(client, baseUrl, model, settings.ApiKey.Trim(), payloadJson, ct);
        if (status == System.Net.HttpStatusCode.NotFound)
        {
            var fallback = ExtractSuggestedReplacementModel(body, model)
                           ?? (await FetchGeminiSupportedModelsAsync(client, baseUrl, settings.ApiKey.Trim(), ct))
                              .FirstOrDefault(m => m.Contains("flash", StringComparison.OrdinalIgnoreCase) && !m.Equals(model, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(fallback))
                (status, body) = await PostGeminiAsync(client, baseUrl, fallback, settings.ApiKey.Trim(), payloadJson, ct);
        }
        else if ((int)status == 503 || (int)status == 429)
        {
            // Brief retry then try an alternate available Gemini Flash/Pro model during peak demand spikes
            await Task.Delay(550, ct);
            (status, body) = await PostGeminiAsync(client, baseUrl, model, settings.ApiKey.Trim(), payloadJson, ct);
            if ((int)status == 503 || (int)status == 429)
            {
                var candidates = await FetchGeminiSupportedModelsAsync(client, baseUrl, settings.ApiKey.Trim(), ct);
                var alt = candidates.FirstOrDefault(m =>
                    !m.Equals(model, StringComparison.OrdinalIgnoreCase) &&
                    m.Contains("gemini", StringComparison.OrdinalIgnoreCase) &&
                    (m.Contains("flash", StringComparison.OrdinalIgnoreCase) || m.Contains("pro", StringComparison.OrdinalIgnoreCase)));
                if (!string.IsNullOrWhiteSpace(alt))
                    (status, body) = await PostGeminiAsync(client, baseUrl, alt, settings.ApiKey.Trim(), payloadJson, ct);
            }
        }

        if ((int)status < 200 || (int)status >= 300)
            throw new HttpRequestException($"Error Gemini ({(int)status}): {TruncateError(body)}");

        using var doc = JsonDocument.Parse(body);
        var parts = doc.RootElement.GetProperty("candidates")[0].GetProperty("content").GetProperty("parts");
        var sb = new StringBuilder();
        foreach (var p in parts.EnumerateArray())
        {
            if (p.TryGetProperty("text", out var txt))
                sb.Append(txt.GetString());
        }
        return sb.ToString();
    }

    public static async Task<List<string>> ListAvailableModelsAsync(
        AiSettings settings,
        HttpMessageInvoker? httpOverride = null,
        CancellationToken ct = default)
    {
        if (settings.Provider != AiProviderKind.GoogleGemini)
            return [];
        if (string.IsNullOrWhiteSpace(settings.ApiKey))
            throw new InvalidOperationException("Ingresa tu API Key primero.");

        using var ownedClient = httpOverride == null ? new HttpClient { Timeout = TimeSpan.FromSeconds(20) } : null;
        var invoker = httpOverride ?? ownedClient!;
        return await FetchGeminiSupportedModelsAsync(invoker, settings.EndpointUrl.Trim().TrimEnd('/'), settings.ApiKey.Trim(), ct);
    }

    private static string NormalizeGeminiModel(string? raw)
    {
        var m = string.IsNullOrWhiteSpace(raw) ? "gemini-3.8-flash" : raw.Trim();
        return m.StartsWith("models/", StringComparison.OrdinalIgnoreCase) ? m["models/".Length..] : m;
    }

    private static string? ExtractSuggestedReplacementModel(string errorBody, string failedModel)
    {
        foreach (Match m in SuggestedModelRegex().Matches(errorBody))
        {
            var candidate = m.Groups[1].Value;
            if (!string.Equals(candidate, failedModel, StringComparison.OrdinalIgnoreCase))
                return candidate;
        }
        return null;
    }

    private static async Task<(System.Net.HttpStatusCode Status, string Body)> PostGeminiAsync(
        HttpMessageInvoker client,
        string baseUrl,
        string model,
        string apiKey,
        string payloadJson,
        CancellationToken ct)
    {
        var url = $"{baseUrl}/models/{Uri.EscapeDataString(model)}:generateContent?key={Uri.EscapeDataString(apiKey)}";
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Content = new StringContent(payloadJson, Encoding.UTF8, "application/json");
        using var resp = await client.SendAsync(req, ct);
        return (resp.StatusCode, await resp.Content.ReadAsStringAsync(ct));
    }

    private static async Task<List<string>> FetchGeminiSupportedModelsAsync(
        HttpMessageInvoker client,
        string baseUrl,
        string apiKey,
        CancellationToken ct)
    {
        var result = new List<string>();
        try
        {
            var url = $"{baseUrl}/models?key={Uri.EscapeDataString(apiKey)}";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            using var resp = await client.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return result;
            var body = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("models", out var arr)) return result;
            foreach (var item in arr.EnumerateArray())
            {
                bool supportsGen = false;
                if (item.TryGetProperty("supportedGenerationMethods", out var methods))
                {
                    foreach (var m in methods.EnumerateArray())
                    {
                        if (string.Equals(m.GetString(), "generateContent", StringComparison.OrdinalIgnoreCase))
                            supportsGen = true;
                    }
                }
                if (!supportsGen) continue;
                var name = item.GetProperty("name").GetString() ?? string.Empty;
                if (name.StartsWith("models/", StringComparison.OrdinalIgnoreCase))
                    name = name["models/".Length..];
                if (!string.IsNullOrWhiteSpace(name))
                    result.Add(name);
            }
        }
        catch
        {
            // Ignore discovery failures cleanly
        }
        return result;
    }

    private static async Task<string> SendAnthropicAsync(
        HttpMessageInvoker client,
        AiSettings settings,
        string systemPrompt,
        IReadOnlyList<AiChatTurn> history,
        CancellationToken ct)
    {
        var messages = history.TakeLast(12).Select(t => new
        {
            role = t.Role.Equals("assistant", StringComparison.OrdinalIgnoreCase) ? "assistant" : "user",
            content = t.Content
        }).ToArray();

        var payload = new
        {
            model = string.IsNullOrWhiteSpace(settings.ModelName) ? "claude-3-5-sonnet-latest" : settings.ModelName.Trim(),
            max_tokens = 1200,
            system = systemPrompt,
            messages
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, settings.EndpointUrl.Trim());
        req.Headers.Add("x-api-key", settings.ApiKey.Trim());
        req.Headers.Add("anthropic-version", "2023-06-01");
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var resp = await client.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"Error Anthropic ({(int)resp.StatusCode}): {TruncateError(body)}");

        using var doc = JsonDocument.Parse(body);
        var contentArr = doc.RootElement.GetProperty("content");
        var sb = new StringBuilder();
        foreach (var item in contentArr.EnumerateArray())
        {
            if (item.TryGetProperty("text", out var txt))
                sb.Append(txt.GetString());
        }
        return sb.ToString();
    }

    private static string TruncateError(string raw) =>
        raw.Length <= 260 ? raw : raw[..260] + "...";
}
