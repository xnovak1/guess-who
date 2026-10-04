using GuessWho.Game.Application;
using GuessWho.Game.Infrastructure.AnswerEngines;

namespace GuessWho.Game.UnitTests.Infrastructure;

public class FakeAnswerEngineTests
{
    private const string Knowledge = "# Marie Curie\n\nA Polish physicist and chemist who researched radioactivity.\n";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Was she a physicist?", """{"answer":"yes"}""")]
    [InlineData("Was she POLISH?", """{"answer":"yes"}""")]
    [InlineData("Was she an astronaut?", """{"answer":"no"}""")]
    [InlineData("Is it?", """{"answer":"dont_know"}""")]
    public async Task AnswersYesWhenAQuestionKeywordAppearsInTheKnowledge(string question, string expected)
    {
        var answer = await new FakeAnswerEngine().AnswerAsync(new AnswerRequest(question, "Marie Curie", Knowledge), Ct);

        answer.ShouldBe(EngineAnswer.Success(expected));
    }

    [Theory]
    [InlineData("Is it Marie Curie?")]
    [InlineData("curie")]
    public async Task AnswersCorrectWhenTheQuestionNamesThePerson(string question)
    {
        var answer = await new FakeAnswerEngine().AnswerAsync(new AnswerRequest(question, "Marie Curie", Knowledge), Ct);

        answer.ShouldBe(EngineAnswer.Success("""{"answer":"correct"}"""));
    }
}
