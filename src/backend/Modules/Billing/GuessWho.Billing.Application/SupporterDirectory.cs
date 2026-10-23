using GuessWho.Billing.Contracts;

namespace GuessWho.Billing.Application;

public sealed class SupporterDirectory(IDonationRepository donations) : ISupporterDirectory
{
    public async Task<bool> IsSupporterAsync(Guid userId, CancellationToken cancellationToken) =>
        (await donations.GetPayingUsersAsync([userId], cancellationToken)).Count > 0;

    public Task<IReadOnlySet<Guid>> GetSupportersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);

        return userIds.Count == 0
            ? Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>())
            : donations.GetPayingUsersAsync(userIds, cancellationToken);
    }
}
