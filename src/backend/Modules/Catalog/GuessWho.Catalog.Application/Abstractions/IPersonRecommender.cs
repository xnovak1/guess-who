using GuessWho.SharedKernel;

namespace GuessWho.Catalog.Application.Abstractions;

/// <summary>Proposes famous people who would make good daily puzzles.</summary>
public interface IPersonRecommender
{
    /// <summary>
    /// Proposes about <paramref name="count"/> well-known people from many fields, none of them named in
    /// <paramref name="excludedNames"/>. Titles are unchecked: they may be missing or point at the wrong page.
    /// </summary>
    Task<Result<IReadOnlyList<PersonCandidate>>> RecommendAsync(
        int count, IReadOnlyCollection<string> excludedNames, CancellationToken cancellationToken);
}

/// <param name="Name">The name people know them by.</param>
/// <param name="WikipediaTitle">Title of their English Wikipedia article, as the recommender believes it to be.</param>
public sealed record PersonCandidate(string Name, string WikipediaTitle);

public static class PersonRecommenderErrors
{
    public static readonly Error Failed = Error.Unavailable(
        "recommendations.failed", "The recommendation model could not suggest people. Try again in a moment.");

    public static readonly Error InvalidOutput = Error.Unavailable(
        "recommendations.invalid_output", "The recommendation model returned an answer that is not a list of people. Try again.");

    public static readonly Error TimedOut = Error.Unavailable(
        "recommendations.timed_out", "The recommendation model took too long to answer. Try again.");
}
