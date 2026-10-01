using System.Text.RegularExpressions;
using GuessWho.SharedKernel;

namespace GuessWho.Game.Domain;

/// <summary>One player's game for one day: the questions asked and whether the person was guessed.</summary>
public sealed partial class GameSession : Entity<Guid>
{
    public const int MaxQuestions = 100;
    public const int MaxQuestionLength = 200;

    private readonly List<GameQuestion> _questions = [];

    private GameSession(Guid id, Guid playerId, DateOnly puzzleDate, Guid personId)
        : base(id)
    {
        PlayerId = playerId;
        PuzzleDate = puzzleDate;
        PersonId = personId;
        Status = GameStatus.InProgress;
    }

    // Used by EF Core.
    private GameSession()
        : base(Guid.Empty)
    {
    }

    /// <summary>Anonymous player id or user id.</summary>
    public Guid PlayerId { get; private set; }

    public DateOnly PuzzleDate { get; private set; }

    /// <summary>The person of the day, captured when the session starts.</summary>
    public Guid PersonId { get; private set; }

    public GameStatus Status { get; private set; }

    public DateTimeOffset? SolvedAt { get; private set; }

    public IReadOnlyList<GameQuestion> Questions => _questions;

    public static GameSession Start(Guid playerId, DateOnly puzzleDate, Guid personId) =>
        new(Guid.CreateVersion7(), playerId, puzzleDate, personId);

    /// <summary>Trims and collapses whitespace; rejects empty and over-long questions.</summary>
    public static Result<string> NormalizeQuestion(string? text)
    {
        var normalized = Whitespace().Replace(text ?? string.Empty, " ").Trim();
        if (normalized.Length == 0)
        {
            return GameErrors.QuestionEmpty;
        }

        return normalized.Length > MaxQuestionLength ? GameErrors.QuestionTooLong : normalized;
    }

    /// <summary>Checked before an answer is computed, so no work is spent on questions that cannot be asked.</summary>
    public Result EnsureCanAsk()
    {
        if (Status == GameStatus.Solved)
        {
            return Result.Failure(GameErrors.AlreadySolved);
        }

        return _questions.Count >= MaxQuestions
            ? Result.Failure(GameErrors.QuestionLimitReached)
            : Result.Success();
    }

    public Result<GameQuestion> Ask(string text, Answer answer, DateTimeOffset askedAt)
    {
        var canAsk = EnsureCanAsk();
        if (canAsk.IsFailure)
        {
            return canAsk.Error;
        }

        var normalized = NormalizeQuestion(text);
        if (normalized.IsFailure)
        {
            return normalized.Error;
        }

        var question = new GameQuestion(_questions.Count + 1, normalized.Value, answer, askedAt);
        _questions.Add(question);

        if (answer == Answer.Correct)
        {
            Status = GameStatus.Solved;
            SolvedAt = askedAt;
        }

        return question;
    }

    /// <summary>Hands the session over to another player, e.g. when an anonymous player signs in.</summary>
    public void TransferTo(Guid playerId)
    {
        if (playerId == Guid.Empty)
        {
            throw new ArgumentException("A player id is required.", nameof(playerId));
        }

        PlayerId = playerId;
    }

    /// <summary>
    /// Whether this session should be kept over <paramref name="other"/> for the same day when two players
    /// are merged: a solved game beats an unsolved one; otherwise the one with more questions wins.
    /// </summary>
    public bool IsFurtherThan(GameSession other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (Status != other.Status)
        {
            return Status == GameStatus.Solved;
        }

        return _questions.Count > other._questions.Count;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}

/// <param name="Number">1-based position of the question within the session.</param>
public sealed record GameQuestion(int Number, string Text, Answer Answer, DateTimeOffset AskedAt);
