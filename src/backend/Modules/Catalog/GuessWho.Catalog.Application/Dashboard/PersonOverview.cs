using GuessWho.Catalog.Application.Imports;
using GuessWho.SharedKernel.Paging;

namespace GuessWho.Catalog.Application.Dashboard;

/// <summary>Where a person stands in the puzzle schedule. The order is used for sorting.</summary>
public enum ScheduleStatus
{
    /// <summary>Never scheduled.</summary>
    NotAssigned,

    /// <summary>Was the puzzle of a past day and is not planned again.</summary>
    Played,

    /// <summary>Scheduled for a future day.</summary>
    Planned,

    /// <summary>The puzzle of today.</summary>
    Today,
}

/// <summary>A person as listed in the admin dashboard.</summary>
/// <param name="LastPlayed">The latest day up to today the person was the puzzle.</param>
/// <param name="NextPlanned">The earliest future day the person is scheduled for.</param>
/// <param name="TimesPlayed">Days up to today the person was the puzzle.</param>
/// <param name="HasSummary">The compact fact sheet the answer engine needs exists.</param>
/// <param name="Import">The person's latest background import job; <c>null</c> for people imported before jobs existed.</param>
public sealed record PersonOverviewRow(
    Guid Id,
    string DisplayName,
    IReadOnlyList<string> Aliases,
    bool IsActive,
    bool IsPlayable,
    bool HasImage,
    bool HasSummary,
    DateTimeOffset? KnowledgeFetchedAt,
    ScheduleStatus Status,
    DateOnly? LastPlayed,
    DateOnly? NextPlanned,
    int TimesPlayed,
    ImportJobDetails? Import = null);

/// <param name="Search">Matches the display name or an alias, ignoring case.</param>
public sealed record PersonOverviewFilter(string? Search, ScheduleStatus? Status, bool? Active, bool? Playable);

/// <summary>Reads the people overview; filtering, sorting and paging happen in the database.</summary>
public interface IPersonOverviewReader
{
    Task<PagedResult<PersonOverviewRow>> ReadAsync(
        PersonOverviewFilter filter, PageRequest page, DateOnly today, CancellationToken cancellationToken);
}

public static class PersonOverviewSort
{
    public const string Name = "name";
    public const string Status = "status";
    public const string LastPlayed = "lastPlayed";
    public const string NextPlanned = "nextPlanned";
    public const string TimesPlayed = "timesPlayed";

    public static readonly IReadOnlySet<string> Keys =
        new HashSet<string>([Name, Status, LastPlayed, NextPlanned, TimesPlayed], StringComparer.OrdinalIgnoreCase);
}
