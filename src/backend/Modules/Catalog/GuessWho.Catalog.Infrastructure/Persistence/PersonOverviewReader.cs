using GuessWho.Catalog.Application.Dashboard;
using GuessWho.Catalog.Application.Imports;
using GuessWho.SharedKernel.Paging;
using Microsoft.EntityFrameworkCore;

namespace GuessWho.Catalog.Infrastructure.Persistence;

internal sealed class PersonOverviewReader(CatalogDbContext db) : IPersonOverviewReader
{
    public async Task<PagedResult<PersonOverviewRow>> ReadAsync(
        PersonOverviewFilter filter, PageRequest page, DateOnly today, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);

        var persons = db.Persons.AsNoTracking();
        if (filter.Active is { } active)
        {
            persons = persons.Where(p => p.IsActive == active);
        }

        if (filter.Playable is { } playable)
        {
            persons = persons.Where(p => (p.IsActive && p.Knowledge != null && p.Summary != null) == playable);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = $"%{EscapeLike(filter.Search.Trim())}%";
            persons = persons.Where(p =>
                EF.Functions.ILike(p.DisplayName, pattern, "\\")
                || p.Aliases.Any(a => EF.Functions.ILike(a, pattern, "\\")));
        }

        var rows = persons.Select(p => new
        {
            p.Id,
            p.DisplayName,
            p.Aliases,
            p.IsActive,
            HasKnowledge = p.Knowledge != null,
            HasSummary = p.Summary != null,
            HasImage = p.Image != null,
            KnowledgeFetchedAt = p.Knowledge != null ? (DateTimeOffset?)p.Knowledge.FetchedAt : null,
            LastPlayed = db.DailyPuzzles.Where(d => d.PersonId == p.Id && d.Id <= today).Max(d => (DateOnly?)d.Id),
            NextPlanned = db.DailyPuzzles.Where(d => d.PersonId == p.Id && d.Id > today).Min(d => (DateOnly?)d.Id),
            TimesPlayed = db.DailyPuzzles.Count(d => d.PersonId == p.Id && d.Id <= today),
            Import = db.ImportJobs
                .Where(j => j.PersonId == p.Id)
                .OrderByDescending(j => j.CreatedAt)
                .ThenByDescending(j => j.Id)
                .FirstOrDefault(),
        })
        .Select(r => new
        {
            Row = r,
            // Mirrors ScheduleStatus: today wins over planned, planned over played.
            Status = r.LastPlayed == today ? ScheduleStatus.Today
                : r.NextPlanned != null ? ScheduleStatus.Planned
                : r.LastPlayed != null ? ScheduleStatus.Played
                : ScheduleStatus.NotAssigned,
        });

        if (filter.Status is { } status)
        {
            rows = rows.Where(r => r.Status == status);
        }

        var descending = page.Descending;
        var ordered = (page.Sort ?? PersonOverviewSort.Name).ToUpperInvariant() switch
        {
            "STATUS" => descending ? rows.OrderByDescending(r => r.Status) : rows.OrderBy(r => r.Status),
            "LASTPLAYED" => descending ? rows.OrderByDescending(r => r.Row.LastPlayed) : rows.OrderBy(r => r.Row.LastPlayed),
            "NEXTPLANNED" => descending ? rows.OrderByDescending(r => r.Row.NextPlanned) : rows.OrderBy(r => r.Row.NextPlanned),
            "TIMESPLAYED" => descending ? rows.OrderByDescending(r => r.Row.TimesPlayed) : rows.OrderBy(r => r.Row.TimesPlayed),
            _ => descending ? rows.OrderByDescending(r => r.Row.DisplayName) : rows.OrderBy(r => r.Row.DisplayName),
        };

        var total = await rows.CountAsync(cancellationToken);
        var items = await ordered
            .ThenBy(r => r.Row.DisplayName)
            .ThenBy(r => r.Row.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<PersonOverviewRow>(
            items.Select(r => new PersonOverviewRow(
                r.Row.Id,
                r.Row.DisplayName,
                r.Row.Aliases,
                r.Row.IsActive,
                r.Row.IsActive && r.Row.HasKnowledge && r.Row.HasSummary,
                r.Row.HasImage,
                r.Row.HasSummary,
                r.Row.KnowledgeFetchedAt,
                r.Status,
                r.Row.LastPlayed,
                r.Row.NextPlanned,
                r.Row.TimesPlayed,
                r.Row.Import is null ? null : ImportJobDetails.From(r.Row.Import))).ToList(),
            total,
            page.Page,
            page.PageSize);
    }

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
}
