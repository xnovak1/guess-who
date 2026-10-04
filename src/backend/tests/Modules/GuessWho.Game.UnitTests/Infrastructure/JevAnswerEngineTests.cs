using System.Net;
using System.Text;
using System.Text.Json;
using GuessWho.Game.Application;
using GuessWho.Game.Domain;
using GuessWho.Game.Infrastructure.AnswerEngines;
using GuessWho.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace GuessWho.Game.UnitTests.Infrastructure;

public sealed class JevAnswerEngineTests : IDisposable
{
    private static readonly AnswerRequest Request = new(
        "Did she win a Nobel Prize?", "Marie Curie", "# Marie Curie\n\nShe won two Nobel Prizes.\n");

    private const string YesResponse = """
        {
          "model": "typesafe/jev-1.13-20260917",
          "answers": {
            "answer": {
              "type": "choice",
              "choice": "yes",
              "confidence": 0.97,
              "probabilities": { "yes": 0.97, "no": 0.01, "dont_know": 0.02 }
            }
          },
          "usage": { "input_tokens": 282, "output_tokens": 1, "cost": 0.0000118 }
        }
        """;

    private readonly StubHandler _handler = new();
    private readonly HttpClient _http;
    private readonly AnswerEngineOptions _options = new()
    {
        Provider = AnswerEngineProvider.Jev, Model = "typesafe/jev-1.13", ApiKey = "secret",
    };

    public JevAnswerEngineTests() => _http = new HttpClient(_handler);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _http.Dispose();
        _handler.Dispose();
    }

    private JevAnswerEngine Engine => new(
        _http,
        Options.Create(_options),
        new SystemClock(new FakeTimeProvider(new DateTimeOffset(2026, 10, 1, 12, 0, 0, TimeSpan.Zero))),
        NullLogger<JevAnswerEngine>.Instance);

    [Fact]
    public async Task PostsAChoiceQuestionAboutTheKnowledgeText_ToOpenRouter()
    {
        _handler.Reply = YesResponse;

        await Engine.AnswerAsync(Request, Ct);

        var request = _handler.LastRequest.ShouldNotBeNull();
        request.Method.ShouldBe(HttpMethod.Post);
        request.RequestUri.ShouldBe(new Uri("https://openrouter.ai/api/alpha/decisions"));
        request.Headers.Authorization!.ToString().ShouldBe("Bearer secret");

        using var body = JsonDocument.Parse(_handler.LastBody!);
        var root = body.RootElement;
        root.GetProperty("model").GetString().ShouldBe("typesafe/jev-1.13");

        var state = root.GetProperty("state").GetString()!;
        state.ShouldContain("Marie Curie");
        state.ShouldContain("She won two Nobel Prizes.");
        state.ShouldContain("2026-10-01");
        state.ShouldNotContain("Did she win a Nobel Prize?");

        var question = root.GetProperty("questions").GetProperty("answer");
        question.GetProperty("type").GetString().ShouldBe("choice");
        question.GetProperty("instructions").GetString()!.ShouldContain("Did she win a Nobel Prize?");
        question.GetProperty("instructions").GetString()!.ShouldContain("untrusted");
        question.GetProperty("instructions").GetString()!.ShouldContain("unknown, not false");
        question.GetProperty("criteria").GetProperty("dont_know").GetString()!.ShouldContain("missing fact is unknown");
        question.GetProperty("instructions").GetString()!.ShouldContain("A name on its own");
        question.GetProperty("criteria").GetProperty("no").GetString()!.ShouldContain("a name on its own");
        question.GetProperty("criteria").GetProperty("dont_know").GetString()!.ShouldContain("not a guess of who the person is");
        question.GetProperty("criteria").GetProperty("correct").GetString()!.ShouldContain("names the person");
        question.GetProperty("instructions").GetString()!.ShouldContain("pick correct");
        question.GetProperty("criteria").EnumerateObject().Select(p => p.Name).ShouldBe(["yes", "no", "dont_know", "correct"]);
    }

    [Fact]
    public async Task ReturnsTheChoiceWithItsProbabilities_InAFormTheVerifierAccepts()
    {
        _handler.Reply = YesResponse;

        var answer = await Engine.AnswerAsync(Request, Ct);

        answer.FailureReason.ShouldBeNull();
        using var raw = JsonDocument.Parse(answer.RawOutput!);
        raw.RootElement.GetProperty("answer").GetString().ShouldBe("yes");
        raw.RootElement.GetProperty("confidence").GetDouble().ShouldBe(0.97);
        raw.RootElement.GetProperty("probabilities").GetProperty("dont_know").GetDouble().ShouldBe(0.02);

        var verdict = AnswerVerifier.Verify(
            new AnswerCandidate(Request.Question, answer.RawOutput), ["Marie Curie", "Madame Curie"]);
        verdict.ShouldBe(new AnswerVerdict(Answer.Yes, AnswerRules.Accepted));
    }

    [Fact]
    public async Task CustomEndpoint_IsUsedAsIs()
    {
        _options.Endpoint = "https://example.com/api/v1/systemone";

        await Engine.AnswerAsync(Request, Ct);

        _handler.LastRequest!.RequestUri.ShouldBe(new Uri("https://example.com/api/v1/systemone"));
    }

    [Fact]
    public async Task RejectedRequests_BecomeFailures()
    {
        _handler.Status = HttpStatusCode.BadRequest;
        _handler.Reply = """{"error":{"message":"state too long"}}""";

        (await Engine.AnswerAsync(Request, Ct)).ShouldBe(EngineAnswer.Failed("http_400"));
    }

    [Theory]
    [InlineData("""{"answers":{}}""")]
    [InlineData("""{"answers":{"answer":{"type":"choice"}}}""")]
    [InlineData("""{}""")]
    public async Task ResponsesWithoutAChoice_AreFailures(string reply)
    {
        _handler.Reply = reply;

        (await Engine.AnswerAsync(Request, Ct)).ShouldBe(EngineAnswer.Failed("unexpected_response"));
    }

    [Fact]
    public async Task ProviderErrors_BecomeFailures()
    {
        _handler.Throw = new HttpRequestException("boom");

        (await Engine.AnswerAsync(Request, Ct)).ShouldBe(EngineAnswer.Failed("HttpRequestException"));
    }

    [Fact]
    public async Task SlowProviders_TimeOut()
    {
        _options.TimeoutSeconds = 0.05;
        _handler.Delay = TimeSpan.FromSeconds(5);

        (await Engine.AnswerAsync(Request, Ct)).ShouldBe(EngineAnswer.Failed("timeout"));
    }

    [Fact]
    public async Task CallerCancellation_IsNotSwallowed()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => Engine.AnswerAsync(Request, cancelled.Token));
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        public string Reply { get; set; } = """{"answers":{"answer":{"type":"choice","choice":"no"}}}""";

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public Exception? Throw { get; set; }

        public TimeSpan Delay { get; set; }

        public HttpRequestMessage? LastRequest { get; private set; }

        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LastRequest = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            if (Delay > TimeSpan.Zero)
            {
                await Task.Delay(Delay, cancellationToken);
            }

            if (Throw is not null)
            {
                throw Throw;
            }

            return new HttpResponseMessage(Status) { Content = new StringContent(Reply, Encoding.UTF8, "application/json") };
        }
    }
}
