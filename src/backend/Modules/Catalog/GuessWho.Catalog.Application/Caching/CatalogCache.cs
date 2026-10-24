using System.ComponentModel;
using System.Globalization;
using GuessWho.Catalog.Contracts;
using GuessWho.SharedKernel;
using Microsoft.Extensions.Caching.Hybrid;

namespace GuessWho.Catalog.Application.Caching;

/// <summary>
/// Caches what every player reads on a game day: the puzzle, the knowledge summary the answer engine reads and
/// the photo. Everyone plays the same person, so without it each question would read the database and object
/// storage again. Entries live until the game day ends. Every change of a person or of the schedule invalidates
/// them: object keys alone are not enough, since summarizing the same article revision again keeps its key.
/// </summary>
public sealed class CatalogCache(HybridCache cache, IClock clock)
{
    /// <summary>
    /// How long an instance keeps an entry in its own memory. Once a distributed cache (e.g. Redis) backs
    /// <see cref="HybridCache"/>, other instances learn about an invalidation only from it, so this bounds how
    /// long they may serve stale data. Without one it only means a cheap reload every few minutes.
    /// </summary>
    public static readonly TimeSpan LocalExpiration = TimeSpan.FromMinutes(5);

    /// <summary>Requests that started just before midnight still read the old day.</summary>
    private static readonly TimeSpan Grace = TimeSpan.FromMinutes(5);

    private const string PuzzlesTag = "catalog:puzzles";

    public ValueTask<PuzzleDto?> GetPuzzleAsync(
        DateOnly date, Func<CancellationToken, ValueTask<PuzzleDto?>> load, CancellationToken cancellationToken) =>
        GetOrLoadAsync(PuzzleKey(date), [PuzzlesTag], load, cancellationToken);

    public ValueTask<string?> GetSummaryAsync(
        Guid personId, Func<CancellationToken, ValueTask<string?>> load, CancellationToken cancellationToken) =>
        GetOrLoadAsync($"catalog:summary:{personId}", [PersonTag(personId)], load, cancellationToken);

    public ValueTask<CachedImage?> GetImageAsync(
        Guid personId, Func<CancellationToken, ValueTask<CachedImage?>> load, CancellationToken cancellationToken) =>
        GetOrLoadAsync($"catalog:image:{personId}", [PersonTag(personId)], load, cancellationToken);

    /// <summary>
    /// Call after any saved change of a person: names, activity, knowledge, summary, photo or deletion. Also drops
    /// the cached puzzles, which carry the names.
    /// </summary>
    public async Task InvalidatePersonAsync(Guid personId, CancellationToken cancellationToken) =>
        await cache.RemoveByTagAsync([PersonTag(personId), PuzzlesTag], cancellationToken);

    /// <summary>Call after the person of a day was (re)assigned.</summary>
    public async Task InvalidatePuzzleAsync(DateOnly date, CancellationToken cancellationToken) =>
        await cache.RemoveAsync(PuzzleKey(date), cancellationToken);

    private async ValueTask<T?> GetOrLoadAsync<T>(
        string key, string[] tags, Func<CancellationToken, ValueTask<T?>> load, CancellationToken cancellationToken)
        where T : class
    {
        var expiration = clock.UntilEndOfDay() + Grace;
        var options = new HybridCacheEntryOptions
        {
            Expiration = expiration,
            LocalCacheExpiration = expiration < LocalExpiration ? expiration : LocalExpiration,
        };

        // Concurrent misses of the same key share one load.
        var value = await cache.GetOrCreateAsync(key, load, static (load, token) => load(token), options, tags, cancellationToken);
        if (value is null)
        {
            // Missing data is not kept: once an admin adds it, players must not wait for the next day.
            await cache.RemoveAsync(key, cancellationToken);
        }

        return value;
    }

    private static string PuzzleKey(DateOnly date) =>
        $"catalog:puzzle:{date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";

    private static string PersonTag(Guid personId) => $"catalog:person:{personId}";
}

/// <summary>A cached photo. Never mutated, so the in-memory cache can hand out the same instance.</summary>
[ImmutableObject(true)]
public sealed record CachedImage(byte[] Content, string ContentType);
