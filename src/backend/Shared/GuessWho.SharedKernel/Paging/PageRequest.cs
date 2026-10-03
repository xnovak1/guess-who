namespace GuessWho.SharedKernel.Paging;

/// <summary>Which page of a list to return, and in which order.</summary>
/// <param name="Page">1-based page number.</param>
/// <param name="Sort">Column key to sort by; <c>null</c> for the list's default order.</param>
public sealed record PageRequest(int Page, int PageSize, string? Sort, bool Descending)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public static readonly Error InvalidSort = Error.Validation("paging.invalid_sort", "The list cannot be sorted by this column.");

    public int Skip => (Page - 1) * PageSize;

    /// <summary>Builds a request from query values, clamping the page and page size to sensible ranges.</summary>
    public static PageRequest Create(int? page = null, int? pageSize = null, string? sort = null, bool? descending = null) =>
        new(
            Math.Max(1, page ?? 1),
            Math.Clamp(pageSize ?? DefaultPageSize, 1, MaxPageSize),
            string.IsNullOrWhiteSpace(sort) ? null : sort.Trim(),
            descending ?? false);
}

/// <param name="Total">Number of items over all pages.</param>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public static class PagingExtensions
{
    /// <summary>Cuts one page out of an already filtered and sorted in-memory sequence.</summary>
    public static PagedResult<T> ToPage<T>(this IEnumerable<T> items, PageRequest request)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(request);

        var all = items as IReadOnlyList<T> ?? items.ToList();
        return new PagedResult<T>(all.Skip(request.Skip).Take(request.PageSize).ToList(), all.Count, request.Page, request.PageSize);
    }
}
