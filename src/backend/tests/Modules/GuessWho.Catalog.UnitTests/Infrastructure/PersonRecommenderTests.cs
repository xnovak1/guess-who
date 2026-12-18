using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Infrastructure.Recommendations;
using GuessWho.Catalog.Infrastructure.Summaries;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GuessWho.Catalog.UnitTests.Infrastructure;

public sealed class LlmPersonRecommenderTests : IDisposable
{
    private readonly LlmKnowledgeSummarizerTests.RecordingChatClient _chat = new();
    private readonly KnowledgeSummarizerOptions _options = new()
    {
        Provider = KnowledgeSummarizerProvider.OpenAICompatible, Model = "m",
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _chat.Dispose();

    private LlmPersonRecommender Recommender =>
        new(_chat, Options.Create(_options), NullLogger<LlmPersonRecommender>.Instance);

    [Fact]
    public async Task AsksForCountAndExcludedNames_AndReadsThePeople()
    {
        _chat.Reply = """
            {"people":[{"name":"Marie Curie","wikipedia_title":"Marie Curie"},{"name":"Prince","wikipedia_title":"Prince (musician)"}]}
            """;

        var result = await Recommender.RecommendAsync(12, ["Albert Einstein", "Pelé"], Ct);

        result.Value.ShouldBe([new PersonCandidate("Marie Curie", "Marie Curie"), new PersonCandidate("Prince", "Prince (musician)")]);
        var messages = _chat.LastMessages.ShouldNotBeNull();
        messages.Select(m => m.Role).ShouldBe([ChatRole.System, ChatRole.User]);
        messages[0].Text.ShouldContain("wikipedia_title");
        foreach (var field in LlmPersonRecommender.Fields)
        {
            messages[0].Text.ShouldContain(field);
        }

        messages[1].Text.ShouldContain("Suggest 12 people.");
        messages[1].Text.ShouldContain("Albert Einstein; Pelé");
        _chat.LastOptions!.ResponseFormat.ShouldBe(ChatResponseFormat.Json);
    }

    [Theory]
    [InlineData("```json\n{\"people\":[{\"name\":\"Ada Lovelace\",\"wikipedia_title\":\"Ada Lovelace\"}]}\n```")]
    [InlineData("""{"people":[{"name":"Ada Lovelace","wikipedia_title":"Ada Lovelace"},{"name":"","wikipedia_title":"x"},{"name":"No title"}]}""")]
    public void Parse_AcceptsCodeFences_AndSkipsIncompleteEntries(string output) =>
        LlmPersonRecommender.Parse(output).ShouldBe([new PersonCandidate("Ada Lovelace", "Ada Lovelace")]);

    [Fact]
    public async Task OutputThatIsNotAListOfPeople_IsAnError()
    {
        _chat.Reply = "Here are some people: Marie Curie, Pelé";

        var result = await Recommender.RecommendAsync(10, [], Ct);

        result.Error.ShouldBe(PersonRecommenderErrors.InvalidOutput);
    }

    [Fact]
    public async Task ProviderFailure_IsAnError()
    {
        _chat.Throw = new HttpRequestException("boom");

        var result = await Recommender.RecommendAsync(10, [], Ct);

        result.Error.ShouldBe(PersonRecommenderErrors.Failed);
    }

    [Fact]
    public async Task SlowProvider_TimesOut()
    {
        _options.TimeoutSeconds = 0.05;
        _chat.Delay = TimeSpan.FromSeconds(5);

        var result = await Recommender.RecommendAsync(10, [], Ct);

        result.Error.ShouldBe(PersonRecommenderErrors.TimedOut);
    }
}

public class CuratedPersonRecommenderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void List_HasNoDuplicates_AndEnoughPeopleForTheLargestRequest()
    {
        CuratedPersonRecommender.People.Count.ShouldBeGreaterThanOrEqualTo(100);
        CuratedPersonRecommender.People.Select(p => p.Name).ShouldBeUnique();
        CuratedPersonRecommender.People.Select(p => p.WikipediaTitle).ShouldBeUnique();
    }

    [Fact]
    public async Task PicksTheRequestedNumber_LeavingOutExcludedNames()
    {
        var excluded = CuratedPersonRecommender.People.Take(20).Select(p => p.Name.ToUpperInvariant()).ToList();

        var result = await new CuratedPersonRecommender().RecommendAsync(50, excluded, Ct);

        result.Value.Count.ShouldBe(50);
        result.Value.ShouldAllBe(p => !excluded.Contains(p.Name.ToUpperInvariant()));
        result.Value.Select(p => p.Name).ShouldBeUnique();
    }
}
