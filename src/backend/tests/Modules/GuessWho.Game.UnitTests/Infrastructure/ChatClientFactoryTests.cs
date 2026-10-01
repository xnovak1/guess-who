using GuessWho.Game.Infrastructure.AnswerEngines;
using Microsoft.Extensions.AI;

namespace GuessWho.Game.UnitTests.Infrastructure;

public class ChatClientFactoryTests
{
    [Theory]
    [InlineData(AnswerEngineProvider.OpenAICompatible, "https://openrouter.ai/api/v1", "key")]
    [InlineData(AnswerEngineProvider.OpenAICompatible, null, "key")]
    [InlineData(AnswerEngineProvider.OpenAICompatible, "http://localhost:1234/v1", null)]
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
    public void FakeProvider_HasNoChatClient()
    {
        Should.Throw<InvalidOperationException>(() =>
            ChatClientFactory.Create(new AnswerEngineOptions { Provider = AnswerEngineProvider.Fake }));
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
    public void RealProviders_NeedAModel(AnswerEngineProvider provider)
    {
        Validate(new AnswerEngineOptions { Provider = provider, ApiKey = "k" })
            .ShouldContain(f => f.Contains("Model", StringComparison.Ordinal));
    }

    [Fact]
    public void HostedProviders_NeedAKey()
    {
        Validate(new AnswerEngineOptions { Provider = AnswerEngineProvider.Anthropic, Model = "m" })
            .ShouldContain(f => f.Contains("ApiKey", StringComparison.Ordinal));
        Validate(new AnswerEngineOptions { Provider = AnswerEngineProvider.OpenAICompatible, Model = "m" })
            .ShouldContain(f => f.Contains("ApiKey", StringComparison.Ordinal));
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
