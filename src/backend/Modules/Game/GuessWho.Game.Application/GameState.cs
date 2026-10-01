using GuessWho.Game.Domain;

namespace GuessWho.Game.Application;

public enum GameProgress
{
    NotStarted,
    InProgress,
    Solved,
}

/// <summary>What a player sees of today's game.</summary>
/// <param name="Questions">Newest first.</param>
/// <param name="RevealedName">The name of the person, only once solved.</param>
public sealed record GameState(
    DateOnly Date,
    GameProgress Progress,
    IReadOnlyList<QuestionView> Questions,
    int QuestionsLeft,
    string? RevealedName)
{
    public static GameState Of(DateOnly date, GameSession? session, string displayName)
    {
        if (session is null)
        {
            return new GameState(date, GameProgress.NotStarted, [], GameSession.MaxQuestions, null);
        }

        var solved = session.Status == GameStatus.Solved;
        return new GameState(
            date,
            solved ? GameProgress.Solved : GameProgress.InProgress,
            session.Questions.Reverse().Select(QuestionView.From).ToList(),
            GameSession.MaxQuestions - session.Questions.Count,
            solved ? displayName : null);
    }
}

public sealed record QuestionView(int Number, string Text, Answer Answer, DateTimeOffset AskedAt)
{
    public static QuestionView From(GameQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);

        return new QuestionView(question.Number, question.Text, question.Answer, question.AskedAt);
    }
}

public sealed record AskOutcome(QuestionView Question, GameState State);
