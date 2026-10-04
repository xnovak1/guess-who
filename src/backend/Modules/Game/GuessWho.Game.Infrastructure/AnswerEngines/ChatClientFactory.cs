using GuessWho.SharedKernel.AI;
using Microsoft.Extensions.AI;

namespace GuessWho.Game.Infrastructure.AnswerEngines;

/// <summary>Builds the <see cref="IChatClient"/> of the configured answer engine provider.</summary>
internal static class ChatClientFactory
{
    public static Uri DefaultOpenRouterEndpoint => SharedKernel.AI.ChatClientFactory.DefaultOpenRouterEndpoint;

    /// <param name="http">
    /// Optional HTTP client for the OpenAI-compatible providers (OpenAICompatible, OpenRouter), e.g. to observe the
    /// raw responses; the SDK uses its own client otherwise.
    /// </param>
    public static IChatClient Create(AnswerEngineOptions options, HttpClient? http = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        var provider = options.Provider switch
        {
            AnswerEngineProvider.OpenAICompatible => LlmProvider.OpenAICompatible,
            AnswerEngineProvider.OpenRouter => LlmProvider.OpenRouter,
            AnswerEngineProvider.Anthropic => LlmProvider.Anthropic,
            AnswerEngineProvider.Ollama => LlmProvider.Ollama,
            _ => throw new InvalidOperationException($"Provider {options.Provider} does not use a chat client."),
        };

        return SharedKernel.AI.ChatClientFactory.Create(
            new LlmClientSettings(provider, options.Model!, options.Endpoint, options.ApiKey, options.MaxOutputTokens), http);
    }
}
