using GuessWho.SharedKernel;

namespace GuessWho.Game.Domain;

public static class GameErrors
{
    public static readonly Error QuestionEmpty = Error.Validation("game.question_empty", "Type a question first.");

    public static readonly Error QuestionTooLong = Error.Validation(
        "game.question_too_long", $"Questions can be at most {GameSession.MaxQuestionLength} characters long.");

    public static readonly Error AlreadySolved = Error.Conflict(
        "game.already_solved", "You have already guessed today's person.");

    public static readonly Error QuestionLimitReached = Error.Conflict(
        "game.question_limit_reached", $"You can ask at most {GameSession.MaxQuestions} questions a day.");

    public static readonly Error NoPuzzleToday = Error.Unavailable(
        "game.no_puzzle_today", "There is no famous person to guess today.");

    public static readonly Error NotSolved = Error.NotFound(
        "game.not_solved", "The person is revealed only after you guess them.");

    public static readonly Error ImageMissing = Error.NotFound(
        "game.image_missing", "There is no photo of this person.");

    public static readonly Error ConcurrentRequest = Error.Conflict(
        "game.concurrent_request", "Another question was being answered at the same time; please try again.");
}
