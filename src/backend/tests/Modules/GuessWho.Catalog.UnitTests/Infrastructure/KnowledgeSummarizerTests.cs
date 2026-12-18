using System.Text.Json;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Infrastructure.Summaries;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GuessWho.Catalog.UnitTests.Infrastructure;

public sealed class LlmKnowledgeSummarizerTests : IDisposable
{
    private const string Article = "# Marie Curie\n\nShe won two Nobel Prizes.\n";

    private static readonly SummaryTemplate Template = new("""{"full_name":"Full name","awards":["Awards"]}""");

    private readonly RecordingChatClient _chat = new();
    private readonly KnowledgeSummarizerOptions _options = new()
    {
        Provider = KnowledgeSummarizerProvider.OpenAICompatible, Model = "m",
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _chat.Dispose();

    private LlmKnowledgeSummarizer Summarizer =>
        new(_chat, Template, Options.Create(_options), NullLogger<LlmKnowledgeSummarizer>.Instance);

    [Fact]
    public async Task SendsTemplateInSystemPrompt_AndArticleAsUserMessage()
    {
        await Summarizer.SummarizeAsync("Marie Curie", Article, Ct);

        var messages = _chat.LastMessages.ShouldNotBeNull();
        messages.Select(m => m.Role).ShouldBe([ChatRole.System, ChatRole.User]);
        messages[0].Text.ShouldContain("Marie Curie");
        messages[0].Text.ShouldContain(Template.Text);
        messages[0].Text.ShouldNotContain("She won two Nobel Prizes.");
        messages[1].Text.ShouldContain("<article>\n" + Article);
    }

    [Fact]
    public async Task ReturnsTheJsonObjectCompacted()
    {
        _chat.Reply = """
            {
              "full_name": "Maria Salomea Skłodowska-Curie",
              "awards": [ "Nobel Prize in Physics" ]
            }
            """;

        var summary = await Summarizer.SummarizeAsync("Marie Curie", Article, Ct);

        summary.Value.ShouldBe("""{"full_name":"Maria Salomea Skłodowska-Curie","awards":["Nobel Prize in Physics"]}""");
    }

    [Fact]
    public async Task AcceptsJsonInACodeFence()
    {
        _chat.Reply = "```json\n{\"full_name\": \"Marie Curie\"}\n```";

        (await Summarizer.SummarizeAsync("Marie Curie", Article, Ct)).Value.ShouldBe("""{"full_name":"Marie Curie"}""");
    }

    [Theory]
    [InlineData("Marie Curie was a physicist.")]
    [InlineData("[1, 2]")]
    [InlineData("{\"full_name\": ")]
    public async Task OutputThatIsNoJsonObject_IsInvalid(string reply)
    {
        _chat.Reply = reply;

        (await Summarizer.SummarizeAsync("Marie Curie", Article, Ct)).Error.ShouldBe(KnowledgeSummaryErrors.InvalidOutput);
    }

    [Fact]
    public async Task OutputCutOffAtTheTokenLimit_IsTruncated()
    {
        _chat.Reply = "{}";
        _chat.FinishReason = ChatFinishReason.Length;
        _chat.Usage = new UsageDetails { OutputTokenCount = 8192, ReasoningTokenCount = 7900 };

        var error = (await Summarizer.SummarizeAsync("Marie Curie", Article, Ct)).Error;

        error.Code.ShouldBe(KnowledgeSummaryErrors.Truncated.Code);
        error.Description.ShouldContain("generated 8192 tokens, 7900 of them reasoning");
        error.Description.ShouldContain("MaxOutputTokens");
        error.Description.ShouldContain("ReasoningEffort");
    }

    [Fact]
    public async Task ProviderError_Fails()
    {
        _chat.Throw = new HttpRequestException("boom");

        (await Summarizer.SummarizeAsync("Marie Curie", Article, Ct)).Error.ShouldBe(KnowledgeSummaryErrors.Failed);
    }

    [Fact]
    public async Task SlowModel_TimesOut()
    {
        _options.TimeoutSeconds = 0.05;
        _chat.Delay = TimeSpan.FromSeconds(10);

        (await Summarizer.SummarizeAsync("Marie Curie", Article, Ct)).Error.ShouldBe(KnowledgeSummaryErrors.TimedOut);
    }

    [Fact]
    public async Task RequestsJsonMode_AndPassesOptionalSettingsOnlyWhenSet()
    {
        _options.MaxOutputTokens = 4000;

        await Summarizer.SummarizeAsync("Marie Curie", Article, Ct);

        var options = _chat.LastOptions.ShouldNotBeNull();
        options.MaxOutputTokens.ShouldBe(4000);
        options.ResponseFormat.ShouldBe(ChatResponseFormat.Json);
        options.Temperature.ShouldBeNull();
        options.Reasoning.ShouldBeNull();

        _options.UseJsonMode = false;
        _options.Temperature = 0;
        _options.ReasoningEffort = ReasoningEffort.Low;
        await Summarizer.SummarizeAsync("Marie Curie", Article, Ct);

        options = _chat.LastOptions.ShouldNotBeNull();
        options.ResponseFormat.ShouldBeNull();
        options.Temperature.ShouldBe(0);
        options.Reasoning!.Effort.ShouldBe(ReasoningEffort.Low);
    }

    internal sealed class RecordingChatClient : IChatClient
    {
        public string Reply { get; set; } = "{}";

        public ChatFinishReason? FinishReason { get; set; } = ChatFinishReason.Stop;

        public UsageDetails? Usage { get; set; }

        public Exception? Throw { get; set; }

        public TimeSpan Delay { get; set; }

        public IList<ChatMessage>? LastMessages { get; private set; }

        public ChatOptions? LastOptions { get; private set; }

        public async Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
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

            return new ChatResponse(new ChatMessage(ChatRole.Assistant, Reply)) { FinishReason = FinishReason, Usage = Usage };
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

public class FakeKnowledgeSummarizerTests
{
    [Fact]
    public async Task ReturnsJsonWithNameAndStartOfArticle()
    {
        var article = "Physicist. " + new string('x', FakeKnowledgeSummarizer.MaxExcerptChars);

        var summary = await new FakeKnowledgeSummarizer().SummarizeAsync(
            "Marie Curie", article, TestContext.Current.CancellationToken);

        using var json = JsonDocument.Parse(summary.Value);
        json.RootElement.GetProperty("full_name").GetString().ShouldBe("Marie Curie");
        var excerpt = json.RootElement.GetProperty("excerpt").GetString().ShouldNotBeNull();
        excerpt.ShouldStartWith("Physicist.");
        excerpt.Length.ShouldBe(FakeKnowledgeSummarizer.MaxExcerptChars);
    }
}

public class KnowledgeSummarizerOptionsTests
{
    private static string[] Validate(KnowledgeSummarizerOptions options) =>
        new ValidateKnowledgeSummarizerOptions().Validate(null, options).Failures?.ToArray() ?? [];

    [Fact]
    public void BundledTemplate_IsAJsonObject()
    {
        var template = SummaryTemplate.Load(new KnowledgeSummarizerOptions().ResolvedTemplatePath);

        using var json = JsonDocument.Parse(template.Text);
        json.RootElement.ValueKind.ShouldBe(JsonValueKind.Object);
        json.RootElement.TryGetProperty("full_name", out _).ShouldBeTrue();
    }

    [Fact]
    public void FakeProvider_NeedsNothing()
    {
        Validate(new KnowledgeSummarizerOptions()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(KnowledgeSummarizerProvider.Anthropic)]
    [InlineData(KnowledgeSummarizerProvider.OpenRouter)]
    [InlineData(KnowledgeSummarizerProvider.OpenAICompatible)]
    public void HostedProviders_NeedModelAndKey(KnowledgeSummarizerProvider provider)
    {
        var failures = Validate(new KnowledgeSummarizerOptions { Provider = provider });

        failures.ShouldContain(f => f.Contains("Model", StringComparison.Ordinal));
        failures.ShouldContain(f => f.Contains("ApiKey", StringComparison.Ordinal));
        Validate(new KnowledgeSummarizerOptions { Provider = provider, Model = "m", ApiKey = "k" }).ShouldBeEmpty();
    }

    [Fact]
    public void SelfHostedServers_MayRunWithoutKey()
    {
        Validate(new KnowledgeSummarizerOptions { Provider = KnowledgeSummarizerProvider.Ollama, Model = "m" }).ShouldBeEmpty();
        Validate(new KnowledgeSummarizerOptions
        {
            Provider = KnowledgeSummarizerProvider.OpenAICompatible, Model = "m", Endpoint = "http://localhost:1234/v1",
        }).ShouldBeEmpty();
    }

    [Fact]
    public void Endpoint_MustBeAnHttpUrl()
    {
        Validate(new KnowledgeSummarizerOptions { Provider = KnowledgeSummarizerProvider.Ollama, Model = "m", Endpoint = "nope" })
            .ShouldContain(f => f.Contains("Endpoint", StringComparison.Ordinal));
    }

    [Fact]
    public void MissingOrInvalidTemplate_IsReported()
    {
        Validate(new KnowledgeSummarizerOptions { TemplatePath = "/no/such/template.json" })
            .ShouldContain(f => f.Contains("does not exist", StringComparison.Ordinal));

        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "[\"not an object\"]");
            Validate(new KnowledgeSummarizerOptions { TemplatePath = path })
                .ShouldContain(f => f.Contains("JSON object", StringComparison.Ordinal));

            File.WriteAllText(path, "{ broken");
            Validate(new KnowledgeSummarizerOptions { TemplatePath = path })
                .ShouldContain(f => f.Contains("not valid JSON", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void BlankEnvironmentSettings_CountAsUnset()
    {
        // Docker compose passes unset variables as empty strings.
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Catalog:Summarizer:Provider"] = "Fake",
                ["Catalog:Summarizer:Model"] = "",
                ["Catalog:Summarizer:TemplatePath"] = "",
                ["Catalog:Summarizer:ReasoningEffort"] = "",
            })
            .Build();

        var options = configuration.GetSection(KnowledgeSummarizerOptions.SectionName).Get<KnowledgeSummarizerOptions>()!;

        options.Model.ShouldBeNull();
        options.TemplatePath.ShouldBeNull();
        options.ReasoningEffort.ShouldBeNull();
        Validate(options).ShouldBeEmpty();
    }
}
