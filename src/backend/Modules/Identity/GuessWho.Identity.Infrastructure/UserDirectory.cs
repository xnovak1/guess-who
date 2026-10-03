using GuessWho.Identity.Contracts;
using GuessWho.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GuessWho.Identity.Infrastructure;

internal sealed class UserDirectory(UsersDbContext db) : IUserDirectory
{
    public async Task<IReadOnlyDictionary<Guid, string>> GetUsernamesAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        return await db.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id) && u.UserName != null)
            .ToDictionaryAsync(u => u.Id, u => u.UserName!, cancellationToken);
    }

    public async Task<UserCounts> GetCountsAsync(DateTimeOffset newSince, CancellationToken cancellationToken)
    {
        var total = await db.Users.CountAsync(cancellationToken);
        var recent = await db.Users.CountAsync(u => u.CreatedAt >= newSince, cancellationToken);
        return new UserCounts(total, recent);
    }
}
