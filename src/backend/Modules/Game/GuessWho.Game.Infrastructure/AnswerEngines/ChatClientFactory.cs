using System.ClientModel;
using Anthropic;
using Microsoft.Extensions.AI;
using OllamaSharp;
using OpenAI;

namespace GuessWho.Game.Infrastructure.AnswerEngines;

/// <summary>Builds the <see cref="IChatClient"/> of the configured provider. Nothing else knows about providers.</summary>
internal static class ChatClientFactory
{
    private static readonly Uri DefaultOllamaEndpoint = new("http://localhost:11434");

    public static IChatClient Create(AnswerEngineOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return options.Provider switch
        {
            AnswerEngineProvider.OpenAICompatible => CreateOpenAICompatible(options),
            AnswerEngineProvider.Anthropic => new AnthropicClient { ApiKey = options.ApiKey }
                .AsIChatClient(options.Model, options.MaxOutputTokens),
            AnswerEngineProvider.Ollama => new OllamaApiClient(
                options.Endpoint is null ? DefaultOllamaEndpoint : new Uri(options.Endpoint), options.Model!),
            _ => throw new InvalidOperationException($"Provider {options.Provider} does not use a chat client."),
        };
    }

    private static IChatClient CreateOpenAICompatible(AnswerEngineOptions options)
    {
        var clientOptions = new OpenAIClientOptions();
        if (options.Endpoint is not null)
        {
            clientOptions.Endpoint = new Uri(options.Endpoint);
        }

        // Self-hosted servers often need no key, but the SDK requires a non-empty credential.
        var credential = new ApiKeyCredential(string.IsNullOrWhiteSpace(options.ApiKey) ? "unused" : options.ApiKey);
        return new OpenAIClient(credential, clientOptions).GetChatClient(options.Model).AsIChatClient();
    }
}
