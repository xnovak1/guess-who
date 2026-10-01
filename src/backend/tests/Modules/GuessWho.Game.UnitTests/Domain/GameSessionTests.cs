using GuessWho.Game.Domain;

namespace GuessWho.Game.UnitTests.Domain;

public class GameSessionTests
{
    private static readonly DateOnly Today = new(2026, 10, 1);
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);

    private static GameSession NewSession() => GameSession.Start(Guid.NewGuid(), Today, Guid.NewGuid());

    [Fact]
    public void Start_CreatesEmptySessionInProgress()
    {
        var player = Guid.NewGuid();
        var person = Guid.NewGuid();

        var session = GameSession.Start(player, Today, person);

        session.Id.ShouldNotBe(Guid.Empty);
        session.PlayerId.ShouldBe(player);
        session.PuzzleDate.ShouldBe(Today);
        session.PersonId.ShouldBe(person);
        session.Status.ShouldBe(GameStatus.InProgress);
        session.SolvedAt.ShouldBeNull();
        session.Questions.ShouldBeEmpty();
    }

    [Fact]
    public void Ask_AppendsNumberedQuestionsWithNormalizedText()
    {
        var session = NewSession();

        session.Ask("  Is she   alive? ", Answer.No, Now).IsSuccess.ShouldBeTrue();
        var second = session.Ask("Is she a scientist?", Answer.Yes, Now.AddMinutes(1)).Value;

        session.Questions.Select(q => (q.Number, q.Text, q.Answer)).ShouldBe(
        [
            (1, "Is she alive?", Answer.No),
            (2, "Is she a scientist?", Answer.Yes),
        ]);
        second.AskedAt.ShouldBe(Now.AddMinutes(1));
        session.Status.ShouldBe(GameStatus.InProgress);
    }

    [Fact]
    public void Ask_WithCorrectAnswer_SolvesTheGame()
    {
        var session = NewSession();

        session.Ask("Is it Marie Curie?", Answer.Correct, Now);

        session.Status.ShouldBe(GameStatus.Solved);
        session.SolvedAt.ShouldBe(Now);
    }

    [Fact]
    public void Ask_AfterSolving_IsRejected()
    {
        var session = NewSession();
        session.Ask("Marie Curie", Answer.Correct, Now);

        session.EnsureCanAsk().Error.ShouldBe(GameErrors.AlreadySolved);
        session.Ask("Is she alive?", Answer.No, Now).Error.ShouldBe(GameErrors.AlreadySolved);
        session.Questions.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void NormalizeQuestion_RejectsEmptyText(string? text)
    {
        GameSession.NormalizeQuestion(text).Error.ShouldBe(GameErrors.QuestionEmpty);
    }

    [Fact]
    public void NormalizeQuestion_RejectsTooLongText()
    {
        GameSession.NormalizeQuestion(new string('a', GameSession.MaxQuestionLength + 1))
            .Error.ShouldBe(GameErrors.QuestionTooLong);
        GameSession.NormalizeQuestion(new string('a', GameSession.MaxQuestionLength)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Ask_WithInvalidText_IsRejected()
    {
        NewSession().Ask(" ", Answer.Yes, Now).Error.ShouldBe(GameErrors.QuestionEmpty);
    }

    [Fact]
    public void Ask_BeyondDailyLimit_IsRejected()
    {
        var session = NewSession();
        for (var i = 0; i < GameSession.MaxQuestions; i++)
        {
            session.Ask($"Question {i}?", Answer.No, Now).IsSuccess.ShouldBeTrue();
        }

        session.EnsureCanAsk().Error.ShouldBe(GameErrors.QuestionLimitReached);
        session.Ask("One more?", Answer.No, Now).Error.ShouldBe(GameErrors.QuestionLimitReached);
    }

    [Fact]
    public void TransferTo_ChangesThePlayer()
    {
        var session = NewSession();
        var user = Guid.NewGuid();

        session.TransferTo(user);

        session.PlayerId.ShouldBe(user);
        Should.Throw<ArgumentException>(() => session.TransferTo(Guid.Empty));
    }

    [Fact]
    public void IsFurtherThan_PrefersSolvedThenMoreQuestions()
    {
        var solved = NewSession();
        solved.Ask("Marie Curie", Answer.Correct, Now);
        var longer = NewSession();
        longer.Ask("Alive?", Answer.No, Now);
        longer.Ask("Scientist?", Answer.Yes, Now);
        var shorter = NewSession();
        shorter.Ask("Alive?", Answer.No, Now);

        solved.IsFurtherThan(longer).ShouldBeTrue();
        longer.IsFurtherThan(solved).ShouldBeFalse();
        longer.IsFurtherThan(shorter).ShouldBeTrue();
        shorter.IsFurtherThan(longer).ShouldBeFalse();
        shorter.IsFurtherThan(shorter).ShouldBeFalse();
    }
}
