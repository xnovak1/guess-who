namespace GuessWho.SharedKernel.AI;

/// <summary>LLM providers reachable through a chat API.</summary>
public enum LlmProvider
{
    /// <summary>
    /// Any OpenAI-compatible chat completions API: OpenAI, Azure OpenAI (<c>/openai/v1</c>), OpenRouter,
    /// Groq, Mistral, vLLM, LM Studio and others. Set an endpoint for non-OpenAI hosts.
    /// </summary>
    OpenAICompatible,

    /// <summary>OpenRouter's OpenAI-compatible chat API (<c>https://openrouter.ai/api/v1</c> unless an endpoint is set).</summary>
    OpenRouter,

    /// <summary>Anthropic Claude through the official Anthropic SDK.</summary>
    Anthropic,

    /// <summary>A local or remote Ollama server.</summary>
    Ollama,
}

/// <summary>Everything needed to connect to a chat model.</summary>
/// <param name="Model">Model (or deployment) identifier, as the provider names it.</param>
/// <param name="Endpoint">Base URL of the API; optional except for self-hosted OpenAI-compatible servers.</param>
/// <param name="MaxOutputTokens">Default upper bound of generated tokens (required by the Anthropic client).</param>
public sealed record LlmClientSettings(LlmProvider Provider, string Model, string? Endpoint, string? ApiKey, int MaxOutputTokens);

/// <summary>Validation rules shared by every configuration section that selects an LLM.</summary>
public static class LlmSettingsRules
{
    /// <summary>Hosted APIs need a key; self-hosted OpenAI-compatible servers (custom endpoint) and Ollama may not.</summary>
    public static bool RequiresApiKey(LlmProvider provider, string? endpoint) =>
        provider is LlmProvider.Anthropic or LlmProvider.OpenRouter
        || (provider == LlmProvider.OpenAICompatible && endpoint is null);

    public static bool IsValidEndpoint(string? endpoint) =>
        endpoint is null
        || (Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps));
}
