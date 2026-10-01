namespace GuessWho.Identity.Contracts;

/// <summary>Public facts about registered users, for other modules (e.g. leaderboards).</summary>
public interface IUserDirectory
{
    /// <summary>Usernames of the given users; unknown ids are left out.</summary>
    Task<IReadOnlyDictionary<Guid, string>> GetUsernamesAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}
