using GuessWho.SharedKernel;

namespace GuessWho.Catalog.Domain.Puzzles;

public static class PuzzleErrors
{
    public static readonly Error PersonNotPlayable = Error.Validation(
        "puzzle.person_not_playable", "Only active people with imported knowledge can be scheduled.");

    public static readonly Error NoPlayablePeople = Error.NotFound(
        "puzzle.no_playable_people", "There is no active person with imported knowledge to choose from.");

    public static readonly Error DateInPast = Error.Validation(
        "puzzle.date_in_past", "Puzzles of past days cannot be changed.");

    public static readonly Error AlreadyStarted = Error.Conflict(
        "puzzle.already_started", "The puzzle of today is already set; changing it would break games in progress.");
}
