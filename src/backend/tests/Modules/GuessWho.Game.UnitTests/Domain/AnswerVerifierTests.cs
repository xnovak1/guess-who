using GuessWho.Game.Domain;

namespace GuessWho.Game.UnitTests.Domain;

public class AnswerVerifierTests
{
    private static readonly string[] Person = ["Marie Curie", "Madame Curie"];
    private static readonly string[] Catalog = ["Marie Curie", "Madame Curie", "Albert Einstein", "Einstein", "Isaac Newton"];

    private static AnswerVerdict Verify(string question, string? rawOutput) =>
        AnswerVerifier.Verify(new AnswerCandidate(question, rawOutput), Person, Catalog);

    [Theory]
    [InlineData("yes", Answer.Yes)]
    [InlineData(" YES \n", Answer.Yes)]
    [InlineData("Yes.", Answer.Yes)]
    [InlineData("no", Answer.No)]
    [InlineData("dont_know", Answer.DontKnow)]
    [InlineData("""{"answer":"yes"}""", Answer.Yes)]
    [InlineData("""{ "answer": "NO" }""", Answer.No)]
    [InlineData("""{"answer":"dont_know"}""", Answer.DontKnow)]
    public void WellFormedOutput_IsAccepted(string raw, Answer expected)
    {
        var verdict = Verify("Is she a scientist?", raw);

        verdict.ShouldBe(new AnswerVerdict(expected, AnswerRules.Accepted));
    }

    [Theory]
    [InlineData("Yes, she was a physicist.")]
    [InlineData("maybe")]
    [InlineData("correct")]
    [InlineData("yes no")]
    [InlineData("""{"answer":"maybe"}""")]
    [InlineData("""{"answer":"correct"}""")]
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
    [InlineData("Is it Albert Einstein?", "yes")]
    [InlineData("Is it Einstein?", "dont_know")]
    [InlineData("Isaac Newton", "yes")]
    public void GuessOfAnotherCatalogPerson_IsAlwaysNo(string question, string raw)
    {
        Verify(question, raw).ShouldBe(new AnswerVerdict(Answer.No, AnswerRules.WrongIdentity));
    }

    [Fact]
    public void QuestionsMerelyMentioningOtherPeople_KeepTheModelAnswer()
    {
        Verify("Did she ever meet Albert Einstein?", "yes").ShouldBe(new AnswerVerdict(Answer.Yes, AnswerRules.Accepted));
    }

    [Theory]
    [InlineData("""{"answer":"yes","reason":"Curie was Polish"}""")]
    [InlineData("Yes, Marie")]
    public void OutputMentioningThePerson_IsSuppressed(string raw)
    {
        Verify("Was she Polish?", raw).ShouldBe(new AnswerVerdict(Answer.DontKnow, AnswerRules.NameLeak));
    }

    [Fact]
    public void ModelCannotSolveTheGame_EvenForTheRightName()
    {
        // The deterministic matcher decides correct guesses before the model is asked; if a variant slips
        // through, the model may only confirm it with "yes", never produce "Correct".
        Verify("Is it Mme Curie?", "yes").Answer.ShouldNotBe(Answer.Correct);
    }
}
