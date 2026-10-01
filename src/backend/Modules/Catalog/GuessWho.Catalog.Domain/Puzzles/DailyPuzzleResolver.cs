using GuessWho.SharedKernel;

namespace GuessWho.Catalog.Domain.Puzzles;

/// <summary>
/// Picks the person for a day that has no scheduled puzzle. People never used before are preferred,
/// then those used the longest time ago; ties are broken by a pseudo-random choice seeded by the date,
/// so the pick is deterministic for the same inputs.
/// </summary>
public static class DailyPuzzleResolver
{
    public static Result<Guid> Choose(
        DateOnly date,
        IReadOnlyCollection<Guid> playablePeople,
        IReadOnlyDictionary<Guid, DateOnly> lastUsed)
    {
        ArgumentNullException.ThrowIfNull(playablePeople);
        ArgumentNullException.ThrowIfNull(lastUsed);

        if (playablePeople.Count == 0)
        {
            return PuzzleErrors.NoPlayablePeople;
        }

        var candidates = playablePeople.Where(id => !lastUsed.ContainsKey(id)).ToList();
        if (candidates.Count == 0)
        {
            var oldest = playablePeople.Min(id => lastUsed[id]);
            candidates = playablePeople.Where(id => lastUsed[id] == oldest).ToList();
        }

        candidates.Sort();
        var index = (int)(Mix((ulong)date.DayNumber) % (ulong)candidates.Count);
        return candidates[index];
    }

    // SplitMix64 finalizer: spreads consecutive day numbers across the candidate list.
    private static ulong Mix(ulong value)
    {
        value += 0x9E3779B97F4A7C15UL;
        value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
        value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
        return value ^ (value >> 31);
    }
}
