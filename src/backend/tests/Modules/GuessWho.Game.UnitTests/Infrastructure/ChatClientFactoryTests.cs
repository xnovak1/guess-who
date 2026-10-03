using GuessWho.Game.Infrastructure.AnswerEngines;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;

namespace GuessWho.Game.UnitTests.Infrastructure;

public class ChatClientFactoryTests
{
    [Theory]
    [InlineData(AnswerEngineProvider.OpenAICompatible, "https://openrouter.ai/api/v1", "key")]
    [InlineData(AnswerEngineProvider.OpenAICompatible, null, "key")]
    [InlineData(AnswerEngineProvider.OpenAICompatible, "http://localhost:1234/v1", null)]
    [InlineData(AnswerEngineProvider.OpenRouter, null, "key")]
    [InlineData(AnswerEngineProvider.OpenRouter, "https://openrouter.example/api/v1", "key")]
    [InlineData(AnswerEngineProvider.Anthropic, null, "key")]
    [InlineData(AnswerEngineProvider.Ollama, "http://localhost:11434", null)]
    [InlineData(AnswerEngineProvider.Ollama, null, null)]
    public void CreatesAChatClientForEveryProvider(AnswerEngineProvider provider, string? endpoint, string? apiKey)
    {
        var options = new AnswerEngineOptions { Provider = provider, Model = "some-model", Endpoint = endpoint, ApiKey = apiKey };

        using var client = ChatClientFactory.Create(options);

        client.ShouldNotBeNull();
        client.GetService<ChatClientMetadata>()?.DefaultModelId.ShouldBe("some-model");
    }

    [Fact]
    public void OpenRouter_DefaultsToItsOpenAICompatibleEndpoint()
    {
        using var client = ChatClientFactory.Create(
            new AnswerEngineOptions { Provider = AnswerEngineProvider.OpenRouter, Model = "google/gemini-2.5-flash-lite", ApiKey = "k" });

        client.GetService<ChatClientMetadata>()!.ProviderUri.ShouldBe(ChatClientFactory.DefaultOpenRouterEndpoint);
    }

    [Theory]
    [InlineData(AnswerEngineProvider.Fake)]
    [InlineData(AnswerEngineProvider.Jev)]
    public void ProvidersWithoutChatApi_HaveNoChatClient(AnswerEngineProvider provider)
    {
        Should.Throw<InvalidOperationException>(() =>
            ChatClientFactory.Create(new AnswerEngineOptions { Provider = provider, Model = "m", ApiKey = "k" }));
    }
}

public class AnswerEngineOptionsValidationTests
{
    private static string[] Validate(AnswerEngineOptions options) =>
        new ValidateAnswerEngineOptions().Validate(null, options).Failures?.ToArray() ?? [];

    [Fact]
    public void FakeProvider_NeedsNothing()
    {
        Validate(new AnswerEngineOptions { Provider = AnswerEngineProvider.Fake }).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(AnswerEngineProvider.OpenAICompatible)]
    [InlineData(AnswerEngineProvider.Anthropic)]
    [InlineData(AnswerEngineProvider.Ollama)]
    [InlineData(AnswerEngineProvider.OpenRouter)]
    [InlineData(AnswerEngineProvider.Jev)]
    public void RealProviders_NeedAModel(AnswerEngineProvider provider)
    {
        Validate(new AnswerEngineOptions { Provider = provider, ApiKey = "k" })
            .ShouldContain(f => f.Contains("Model", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(AnswerEngineProvider.Anthropic)]
    [InlineData(AnswerEngineProvider.OpenAICompatible)]
    [InlineData(AnswerEngineProvider.OpenRouter)]
    [InlineData(AnswerEngineProvider.Jev)]
    public void HostedProviders_NeedAKey(AnswerEngineProvider provider)
    {
        Validate(new AnswerEngineOptions { Provider = provider, Model = "m" })
            .ShouldContain(f => f.Contains("ApiKey", StringComparison.Ordinal));
        Validate(new AnswerEngineOptions { Provider = provider, Model = "m", ApiKey = "k" }).ShouldBeEmpty();
    }

    [Fact]
    public void OpenAICompatibleServerWithCustomEndpoint_MayRunWithoutKey()
    {
        Validate(new AnswerEngineOptions
        {
            Provider = AnswerEngineProvider.OpenAICompatible, Model = "m", Endpoint = "http://localhost:1234/v1",
        }).ShouldBeEmpty();
    }

    [Fact]
    public void BlankSettings_CountAsUnset()
    {
        var options = new AnswerEngineOptions { Provider = AnswerEngineProvider.Fake, Model = "", Endpoint = " ", ApiKey = "" };

        options.Model.ShouldBeNull();
        options.Endpoint.ShouldBeNull();
        options.ApiKey.ShouldBeNull();
        Validate(options).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("Low", ReasoningEffort.Low)]
    [InlineData("None", ReasoningEffort.None)]
    public void ReasoningEffort_BindsFromEnvironmentStyleSettings(string value, ReasoningEffort? expected)
    {
        // Docker compose passes unset variables as empty strings.
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["AnswerEngine:ReasoningEffort"] = value })
            .Build();

        configuration.GetSection(AnswerEngineOptions.SectionName).Get<AnswerEngineOptions>()!
            .ReasoningEffort.ShouldBe(expected);
    }

    [Theory]
    [InlineData("not a url")]
    [InlineData("ftp://example.com")]
    public void Endpoint_MustBeAnHttpUrl(string endpoint)
    {
        Validate(new AnswerEngineOptions { Provider = AnswerEngineProvider.Ollama, Model = "m", Endpoint = endpoint })
            .ShouldContain(f => f.Contains("Endpoint", StringComparison.Ordinal));
    }

    [Fact]
    public void Limits_MustBePositive()
    {
        var failures = Validate(new AnswerEngineOptions
        {
            Provider = AnswerEngineProvider.Fake, TimeoutSeconds = 0, MaxOutputTokens = 0,
        });

        failures.ShouldContain(f => f.Contains("TimeoutSeconds", StringComparison.Ordinal));
        failures.ShouldContain(f => f.Contains("MaxOutputTokens", StringComparison.Ordinal));
    }
}
