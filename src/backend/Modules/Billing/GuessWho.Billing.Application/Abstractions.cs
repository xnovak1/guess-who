using GuessWho.Billing.Domain;

namespace GuessWho.Billing.Application;

public interface IDonationRepository
{
    Task<Donation?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<Donation?> GetByIdempotencyKeyAsync(Guid playerId, Guid idempotencyKey, CancellationToken cancellationToken);

    Task<Donation?> GetByCheckoutAsync(string provider, string checkoutId, CancellationToken cancellationToken);

    /// <summary>The given users that have at least one paid donation.</summary>
    Task<IReadOnlySet<Guid>> GetPayingUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    void Add(Donation donation);
}

public interface IBillingUnitOfWork
{
    /// <summary>
    /// Saves pending changes. Returns <c>false</c> when a concurrent request already stored a conflicting
    /// change (e.g. both started a donation with the same idempotency key).
    /// </summary>
    Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken);
}
