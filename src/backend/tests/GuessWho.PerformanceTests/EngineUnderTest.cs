using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GuessWho.Game.Application;
using GuessWho.Game.Infrastructure.AnswerEngines;
using GuessWho.SharedKernel;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GuessWho.PerformanceTests;

/// <summary>Token counts and cost of one engine call; <c>null</c> where the provider did not report it.</summary>
internal sealed record CallUsage(
    long? InputTokens,
    long? CachedInputTokens,
    long? OutputTokens,
    long? ReasoningTokens,
    decimal? CostUsd,
    string? UpstreamProvider,
    string? ServedModel,
    string? ErrorBody);

/// <summary>
/// The app's own answer engine for the configured provider, wired so every call's usage can be read back:
/// the raw HTTP response (OpenRouter reports cost and the upstream provider there) and the chat client's
/// token counts for providers that bring their own HTTP stack.
/// </summary>
internal sealed class EngineUnderTest : IDisposable
{
    private const int MaxErrorChars = 1000;

    private readonly ResponseRecorder _recorder;
    private readonly HttpClient _http;
    private readonly UsageCapturingChatClient? _chat;

    public EngineUnderTest(AnswerEngineOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _recorder = new ResponseRecorder(requestUsageAccounting: options.Provider == AnswerEngineProvider.OpenRouter)
        {
            InnerHandler = new SocketsHttpHandler(),
        };
        _http = new HttpClient(_recorder) { Timeout = Timeout.InfiniteTimeSpan };

        var clock = new SystemClock(TimeProvider.System);
        switch (options.Provider)
        {
            case AnswerEngineProvider.Fake:
                Engine = new FakeAnswerEngine();
                break;
            case AnswerEngineProvider.Jev:
                Engine = new JevAnswerEngine(_http, Options.Create(options), clock, NullLogger<JevAnswerEngine>.Instance);
                break;
            default:
                var shareHttp = options.Provider is AnswerEngineProvider.OpenAICompatible or AnswerEngineProvider.OpenRouter;
                _chat = new UsageCapturingChatClient(ChatClientFactory.Create(options, shareHttp ? _http : null));
                Engine = new LlmAnswerEngine(_chat, Options.Create(options), clock, NullLogger<LlmAnswerEngine>.Instance);
                break;
        }
    }

    public IAnswerEngine Engine { get; }

    public void Reset()
    {
        _recorder.Reset();
        _chat?.Reset();
    }

    /// <summary>Usage of the call since the last <see cref="Reset"/>.</summary>
    public CallUsage LastUsage()
    {
        var body = TryParse(_recorder.LastBody);
        var usage = body?["usage"];
        var chatUsage = _chat?.LastUsage;

        return new CallUsage(
            InputTokens: Long(usage?["prompt_tokens"]) ?? Long(usage?["input_tokens"]) ?? chatUsage?.InputTokenCount,
            CachedInputTokens: Long(usage?["prompt_tokens_details"]?["cached_tokens"]) ?? chatUsage?.CachedInputTokenCount,
            OutputTokens: Long(usage?["completion_tokens"]) ?? Long(usage?["output_tokens"]) ?? chatUsage?.OutputTokenCount,
            ReasoningTokens: Long(usage?["completion_tokens_details"]?["reasoning_tokens"]) ?? chatUsage?.ReasoningTokenCount,
            CostUsd: Decimal(usage?["cost"]),
            UpstreamProvider: String(body?["provider"]),
            ServedModel: String(body?["model"]) ?? _chat?.LastModelId,
            ErrorBody: _recorder.LastStatusOk == false ? Truncate(_recorder.LastBody) : null);
    }

    public void Dispose()
    {
        _chat?.Dispose();
        _http.Dispose();
        _recorder.Dispose();
    }

    private static JsonNode? TryParse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static long? Long(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<long>(out var number) ? number : null;

    private static decimal? Decimal(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<decimal>(out var number) ? number : null;

    private static string? String(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static string? Truncate(string? text) =>
        text is { Length: > MaxErrorChars } ? text[..MaxErrorChars] : text;

    /// <summary>Keeps the last response body; asks OpenRouter to include the cost in its usage report.</summary>
    private sealed class ResponseRecorder(bool requestUsageAccounting) : DelegatingHandler
    {
        public string? LastBody { get; private set; }

        public bool? LastStatusOk { get; private set; }

        public void Reset()
        {
            LastBody = null;
            LastStatusOk = null;
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (requestUsageAccounting && request.Content is not null)
            {
                var json = JsonNode.Parse(await request.Content.ReadAsStringAsync(cancellationToken));
                if (json is JsonObject body)
                {
                    body["usage"] = new JsonObject { ["include"] = true };
                    request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
                }
            }

            var response = await base.SendAsync(request, cancellationToken);
            await response.Content.LoadIntoBufferAsync(cancellationToken);
            LastBody = await response.Content.ReadAsStringAsync(cancellationToken);
            LastStatusOk = response.IsSuccessStatusCode;
            return response;
        }
    }

    private sealed class UsageCapturingChatClient(IChatClient inner) : DelegatingChatClient(inner)
    {
        public UsageDetails? LastUsage { get; private set; }

        public string? LastModelId { get; private set; }

        public void Reset()
        {
            LastUsage = null;
            LastModelId = null;
        }

        public override async Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            var response = await base.GetResponseAsync(messages, options, cancellationToken);
            LastUsage = response.Usage;
            LastModelId = response.ModelId;
            return response;
        }
    }
}
