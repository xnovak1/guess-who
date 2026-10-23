namespace GuessWho.Billing.Contracts;

/// <summary>Which users have donated, for other modules that show a supporter badge.</summary>
public interface ISupporterDirectory
{
    Task<bool> IsSupporterAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The given users that have at least one paid donation.</summary>
    Task<IReadOnlySet<Guid>> GetSupportersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}
