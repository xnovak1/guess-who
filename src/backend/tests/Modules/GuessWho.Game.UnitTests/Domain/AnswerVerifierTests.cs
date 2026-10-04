using GuessWho.Game.Domain;

namespace GuessWho.Game.UnitTests.Domain;

public class AnswerVerifierTests
{
    private static readonly string[] Person = ["Marie Curie", "Madame Curie"];

    private static AnswerVerdict Verify(string question, string? rawOutput) =>
        AnswerVerifier.Verify(new AnswerCandidate(question, rawOutput), Person);

    [Theory]
    [InlineData("yes", Answer.Yes)]
    [InlineData(" YES \n", Answer.Yes)]
    [InlineData("Yes.", Answer.Yes)]
    [InlineData("no", Answer.No)]
    [InlineData("dont_know", Answer.DontKnow)]
    [InlineData("""{"answer":"yes"}""", Answer.Yes)]
    [InlineData("""{ "answer": "NO" }""", Answer.No)]
    [InlineData("""{"answer":"dont_know"}""", Answer.DontKnow)]
    [InlineData("correct", Answer.Correct)]
    [InlineData("""{"answer":"correct"}""", Answer.Correct)]
    public void WellFormedOutput_IsAccepted(string raw, Answer expected)
    {
        var verdict = Verify("Is she a scientist?", raw);

        verdict.ShouldBe(new AnswerVerdict(expected, AnswerRules.Accepted));
    }

    [Theory]
    [InlineData("Yes, she was a physicist.")]
    [InlineData("maybe")]
    [InlineData("yes no")]
    [InlineData("""{"answer":"maybe"}""")]
    [InlineData("""{"verdict":"yes"}""")]
    [InlineData("""{"answer":"yes""")]
    [InlineData("")]
    public void AnythingElse_BecomesDontKnow(string raw)
    {
        Verify("Is she a scientist?", raw).ShouldBe(new AnswerVerdict(Answer.DontKnow, AnswerRules.Unparseable));
    }

    [Fact]
    public void EngineFailure_BecomesDontKnow()
    {
        Verify("Is she a scientist?", null).ShouldBe(new AnswerVerdict(Answer.DontKnow, AnswerRules.EngineFailed));
    }

    [Theory]
    [InlineData("Is it Albert Einstein?", "no", Answer.No)]
    [InlineData("Is it Mme Curie?", "correct", Answer.Correct)]
    [InlineData("curie", """{"answer":"correct"}""", Answer.Correct)]
    public void NameGuesses_AreDecidedByTheEngine(string question, string raw, Answer expected)
    {
        Verify(question, raw).ShouldBe(new AnswerVerdict(expected, AnswerRules.Accepted));
    }

    [Theory]
    [InlineData("""{"answer":"yes","reason":"Curie was Polish"}""")]
    [InlineData("Yes, Marie")]
    public void OutputMentioningThePerson_IsSuppressed(string raw)
    {
        Verify("Was she Polish?", raw).ShouldBe(new AnswerVerdict(Answer.DontKnow, AnswerRules.NameLeak));
    }
}
