namespace GuessWho.Catalog.Domain.Persons;

/// <summary>
/// Compact JSON fact sheet of a person, created by an LLM from the knowledge text of a specific Wikipedia revision
/// and stored in object storage. The answer engine reads this instead of the whole article.
/// </summary>
public sealed record PersonKnowledgeSummary(string ObjectKey, long RevisionId, int Length, DateTimeOffset CreatedAt);
