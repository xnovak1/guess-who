using System.ClientModel;
using System.ClientModel.Primitives;
using Anthropic;
using Microsoft.Extensions.AI;
using OllamaSharp;
using OpenAI;

namespace GuessWho.SharedKernel.AI;

/// <summary>Builds the <see cref="IChatClient"/> of a provider. Nothing else knows about providers.</summary>
public static class ChatClientFactory
{
    private static readonly Uri DefaultOllamaEndpoint = new("http://localhost:11434");

    public static readonly Uri DefaultOpenRouterEndpoint = new("https://openrouter.ai/api/v1");

    /// <param name="http">
    /// Optional HTTP client for the OpenAI-compatible providers (OpenAICompatible, OpenRouter), e.g. to observe the
    /// raw responses; the SDK uses its own client otherwise.
    /// </param>
    public static IChatClient Create(LlmClientSettings settings, HttpClient? http = null)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return settings.Provider switch
        {
            LlmProvider.OpenAICompatible => CreateOpenAICompatible(settings, null, http),
            LlmProvider.OpenRouter => CreateOpenAICompatible(settings, DefaultOpenRouterEndpoint, http),
            LlmProvider.Anthropic => new AnthropicClient { ApiKey = settings.ApiKey }
                .AsIChatClient(settings.Model, settings.MaxOutputTokens),
            LlmProvider.Ollama => new OllamaApiClient(
                settings.Endpoint is null ? DefaultOllamaEndpoint : new Uri(settings.Endpoint), settings.Model),
            _ => throw new InvalidOperationException($"Provider {settings.Provider} is not supported."),
        };
    }

    private static IChatClient CreateOpenAICompatible(LlmClientSettings settings, Uri? defaultEndpoint, HttpClient? http)
    {
        var clientOptions = new OpenAIClientOptions();
        if (settings.Endpoint is not null)
        {
            clientOptions.Endpoint = new Uri(settings.Endpoint);
        }
        else if (defaultEndpoint is not null)
        {
            clientOptions.Endpoint = defaultEndpoint;
        }

        if (http is not null)
        {
            clientOptions.Transport = new HttpClientPipelineTransport(http);
        }

        // Self-hosted servers often need no key, but the SDK requires a non-empty credential.
        var credential = new ApiKeyCredential(string.IsNullOrWhiteSpace(settings.ApiKey) ? "unused" : settings.ApiKey);
        return new OpenAIClient(credential, clientOptions).GetChatClient(settings.Model).AsIChatClient();
    }
}
