using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tf2HudIde.Core.Ai;

public enum AiProviderKind
{
    GoogleGemini,
    OpenAiCompatible,
    AnthropicClaude,
    OllamaLocal
}

public interface IApiSecretProtector
{
    string Protect(string plaintext);
    string Unprotect(string protectedText);
}

internal sealed class PlainFallbackProtector : IApiSecretProtector
{
    public string Protect(string plaintext) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(plaintext));
    public string Unprotect(string protectedText)
    {
        try
        {
            return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(protectedText));
        }
        catch
        {
            return string.Empty;
        }
    }
}

public sealed record AiSettings(
    AiProviderKind Provider,
    string EndpointUrl,
    string ModelName,
    string ApiKey,
    bool AutoApplyActions = false
);

internal sealed record StoredAiSettingsDto(
    AiProviderKind Provider,
    string EndpointUrl,
    string ModelName,
    string ProtectedApiKey,
    bool AutoApplyActions
);

/// <summary>
/// Persists user-supplied AI provider settings and API keys locally outside any TF2 HUD folder.
/// </summary>
public sealed class AiConfigStore
{
    private readonly string _configPath;
    private readonly IApiSecretProtector _protector;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public AiConfigStore(string? configPath = null, IApiSecretProtector? protector = null)
    {
        _configPath = configPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Tf2HudIde",
            "ai-config.json");
        _protector = protector ?? new PlainFallbackProtector();
    }

    public static (string EndpointUrl, string ModelName) GetProviderDefaults(AiProviderKind provider) => provider switch
    {
        AiProviderKind.GoogleGemini => ("https://generativelanguage.googleapis.com/v1beta", "gemini-3.8-flash"),
        AiProviderKind.OpenAiCompatible => ("https://api.openai.com/v1/chat/completions", "gpt-4o-mini"),
        AiProviderKind.AnthropicClaude => ("https://api.anthropic.com/v1/messages", "claude-3-5-sonnet-latest"),
        AiProviderKind.OllamaLocal => ("http://localhost:11434/v1/chat/completions", "qwen2.5-coder:7b"),
        _ => ("https://api.openai.com/v1/chat/completions", "gpt-4o-mini")
    };

    public AiSettings Load()
    {
        var (defUrl, defModel) = GetProviderDefaults(AiProviderKind.GoogleGemini);
        if (!File.Exists(_configPath))
            return new AiSettings(AiProviderKind.GoogleGemini, defUrl, defModel, string.Empty, false);

        try
        {
            var dto = JsonSerializer.Deserialize<StoredAiSettingsDto>(File.ReadAllText(_configPath), JsonOptions);
            if (dto == null)
                return new AiSettings(AiProviderKind.GoogleGemini, defUrl, defModel, string.Empty, false);

            var key = string.IsNullOrEmpty(dto.ProtectedApiKey) ? string.Empty : _protector.Unprotect(dto.ProtectedApiKey);
            var model = dto.ModelName;
            if (dto.Provider == AiProviderKind.GoogleGemini &&
                (string.IsNullOrWhiteSpace(model) || model.Equals("gemini-2.5-flash", StringComparison.OrdinalIgnoreCase)))
            {
                model = defModel;
            }
            return new AiSettings(dto.Provider, dto.EndpointUrl, model, key, dto.AutoApplyActions);
        }
        catch
        {
            return new AiSettings(AiProviderKind.GoogleGemini, defUrl, defModel, string.Empty, false);
        }
    }

    public void Save(AiSettings settings)
    {
        var dir = Path.GetDirectoryName(_configPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var protectedKey = string.IsNullOrEmpty(settings.ApiKey)
            ? string.Empty
            : _protector.Protect(settings.ApiKey);

        var dto = new StoredAiSettingsDto(
            settings.Provider,
            settings.EndpointUrl.Trim(),
            settings.ModelName.Trim(),
            protectedKey,
            settings.AutoApplyActions);

        File.WriteAllText(_configPath, JsonSerializer.Serialize(dto, JsonOptions));
    }
}
