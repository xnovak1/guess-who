using GuessWho.Billing.Application;
using GuessWho.Billing.Domain;

namespace GuessWho.Billing.UnitTests.Application;

/// <summary>In-memory repository and unit of work with the database's unique key on (player, idempotency key).</summary>
internal sealed class FakeBillingStore : IDonationRepository, IBillingUnitOfWork
{
    private readonly List<Donation> _pending = [];

    public List<Donation> Saved { get; } = [];

    /// <summary>Simulates a concurrent request that inserts this donation first, just before the next save.</summary>
    public Donation? InsertedConcurrently { get; set; }

    public Task<Donation?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Saved.SingleOrDefault(d => d.Id == id));

    public Task<Donation?> GetByIdempotencyKeyAsync(Guid playerId, Guid idempotencyKey, CancellationToken cancellationToken) =>
        Task.FromResult(Saved.SingleOrDefault(d => d.PlayerId == playerId && d.IdempotencyKey == idempotencyKey));

    public Task<Donation?> GetByCheckoutAsync(string provider, string checkoutId, CancellationToken cancellationToken) =>
        Task.FromResult(Saved.SingleOrDefault(d => d.Provider == provider && d.CheckoutId == checkoutId));

    public Task<IReadOnlySet<Guid>> GetPayingUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlySet<Guid>>(Saved
            .Where(d => d.Status == DonationStatus.Paid && d.UserId is { } id && userIds.Contains(id))
            .Select(d => d.UserId!.Value)
            .ToHashSet());

    public void Add(Donation donation) => _pending.Add(donation);

    public int SaveCount { get; private set; }

    public Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        if (InsertedConcurrently is { } winner)
        {
            Saved.Add(winner);
            InsertedConcurrently = null;
        }

        foreach (var donation in _pending)
        {
            if (Saved.Any(d => d.PlayerId == donation.PlayerId && d.IdempotencyKey == donation.IdempotencyKey))
            {
                _pending.Clear();
                return Task.FromResult(false);
            }
        }

        Saved.AddRange(_pending);
        _pending.Clear();
        return Task.FromResult(true);
    }
}
