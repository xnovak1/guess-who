using GuessWho.Game.Application;
using GuessWho.Game.Infrastructure.AnswerEngines;
using GuessWho.SharedKernel;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace GuessWho.Game.UnitTests.Infrastructure;

public sealed class LlmAnswerEngineTests : IDisposable
{
    private static readonly AnswerRequest Request = new(
        "Did she win a Nobel Prize?", "Marie Curie", "# Marie Curie\n\nShe won two Nobel Prizes.\n");

    private readonly RecordingChatClient _chat = new();
    private readonly AnswerEngineOptions _options = new() { Provider = AnswerEngineProvider.OpenAICompatible, Model = "m" };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _chat.Dispose();

    private LlmAnswerEngine Engine => new(
        _chat,
        Options.Create(_options),
        new SystemClock(new FakeTimeProvider(new DateTimeOffset(2026, 10, 1, 12, 0, 0, TimeSpan.Zero))),
        NullLogger<LlmAnswerEngine>.Instance);

    [Fact]
    public async Task ReturnsTheModelOutputVerbatim()
    {
        _chat.Reply = """{"answer":"yes"}""";

        var answer = await Engine.AnswerAsync(Request, Ct);

        answer.ShouldBe(EngineAnswer.Success("""{"answer":"yes"}"""));
    }

    [Fact]
    public async Task GroundsTheModelInTheKnowledgeText_AndTreatsTheQuestionAsUntrusted()
    {
        await Engine.AnswerAsync(Request, Ct);

        var messages = _chat.LastMessages.ShouldNotBeNull();
        messages.Select(m => m.Role).ShouldBe([ChatRole.System, ChatRole.User]);

        var system = messages[0].Text;
        system.ShouldContain("Marie Curie");
        system.ShouldContain("She won two Nobel Prizes.");
        system.ShouldContain("2026-10-01");
        system.ShouldContain("dont_know");
        system.ShouldContain("untrusted");
        system.ShouldContain("does not mention is unknown, not false");
        system.ShouldContain("A name on its own");
        system.ShouldContain("If the guess names the person, answer \"correct\"");
        system.IndexOf("A name on its own", StringComparison.Ordinal)
            .ShouldBeLessThan(system.IndexOf("Answer \"dont_know\"", StringComparison.Ordinal));

        messages[1].Text.ShouldContain("Did she win a Nobel Prize?");
        messages[1].Text.ShouldNotContain("Marie Curie");
    }

    [Fact]
    public async Task RequestsAJsonSchemaRestrictedToTheThreeAnswers()
    {
        _options.MaxOutputTokens = 321;

        await Engine.AnswerAsync(Request, Ct);

        var options = _chat.LastOptions.ShouldNotBeNull();
        options.MaxOutputTokens.ShouldBe(321);
        options.Temperature.ShouldBeNull();
        options.Reasoning.ShouldBeNull();
        var format = options.ResponseFormat.ShouldBeOfType<ChatResponseFormatJson>();
        var schema = format.Schema!.Value.GetRawText();
        schema.ShouldContain("\"enum\"");
        schema.ShouldContain("\"dont_know\"");
        schema.ShouldContain("\"correct\"");
    }

    [Fact]
    public async Task OptionalSettings_ArePassedOnlyWhenConfigured()
    {
        _options.Temperature = 0;
        _options.ReasoningEffort = ReasoningEffort.Low;
        _options.UseJsonSchema = false;

        await Engine.AnswerAsync(Request, Ct);

        _chat.LastOptions!.Temperature.ShouldBe(0f);
        _chat.LastOptions.Reasoning!.Effort.ShouldBe(ReasoningEffort.Low);
        _chat.LastOptions.ResponseFormat.ShouldBeNull();
    }

    [Fact]
    public async Task ProviderErrors_BecomeFailures()
    {
        _chat.Throw = new HttpRequestException("boom");

        var answer = await Engine.AnswerAsync(Request, Ct);

        answer.RawOutput.ShouldBeNull();
        answer.FailureReason.ShouldBe("HttpRequestException");
    }

    [Fact]
    public async Task SlowProviders_TimeOut()
    {
        _options.TimeoutSeconds = 0.05;
        _chat.Delay = TimeSpan.FromSeconds(5);

        var answer = await Engine.AnswerAsync(Request, Ct);

        answer.ShouldBe(EngineAnswer.Failed("timeout"));
    }

    [Fact]
    public async Task CallerCancellation_IsNotSwallowed()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => Engine.AnswerAsync(Request, cancelled.Token));
    }

    [Fact]
    public async Task FilteredOrTruncatedResponses_AreFailures()
    {
        _chat.FinishReason = ChatFinishReason.ContentFilter;
        (await Engine.AnswerAsync(Request, Ct)).ShouldBe(EngineAnswer.Failed("content_filter"));

        _chat.FinishReason = ChatFinishReason.Length;
        (await Engine.AnswerAsync(Request, Ct)).ShouldBe(EngineAnswer.Failed("length"));
    }

    private sealed class RecordingChatClient : IChatClient
    {
        public string Reply { get; set; } = """{"answer":"no"}""";

        public ChatFinishReason? FinishReason { get; set; } = ChatFinishReason.Stop;

        public Exception? Throw { get; set; }

        public TimeSpan Delay { get; set; }

        public IList<ChatMessage>? LastMessages { get; private set; }

        public ChatOptions? LastOptions { get; private set; }

        public async Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LastMessages = messages.ToList();
            LastOptions = options;
            if (Delay > TimeSpan.Zero)
            {
                await Task.Delay(Delay, cancellationToken);
            }

            if (Throw is not null)
            {
                throw Throw;
            }

            return new ChatResponse(new ChatMessage(ChatRole.Assistant, Reply)) { FinishReason = FinishReason };
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
