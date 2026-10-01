namespace GuessWho.Game.Contracts;

/// <summary>What other modules may ask of the Game module.</summary>
public interface IGameApi
{
    /// <summary>
    /// Moves an anonymous player's games to a signed-in user. Where both played the same day, the further
    /// game is kept (solved beats unsolved, then more questions; a tie keeps the user's).
    /// </summary>
    /// <returns>How many games now belong to the user that did not before.</returns>
    Task<int> MergePlayerAsync(Guid anonymousPlayerId, Guid userId, CancellationToken cancellationToken);
}
