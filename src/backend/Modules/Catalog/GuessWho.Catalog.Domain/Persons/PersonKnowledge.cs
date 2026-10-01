namespace GuessWho.Catalog.Domain.Persons;

/// <summary>Plain-text knowledge extracted from a specific Wikipedia revision, stored in object storage.</summary>
public sealed record PersonKnowledge(string ObjectKey, long RevisionId, int Length, DateTimeOffset FetchedAt);
