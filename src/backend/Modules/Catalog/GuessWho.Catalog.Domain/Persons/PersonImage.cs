namespace GuessWho.Catalog.Domain.Persons;

/// <summary>The face photo of a person, stored in object storage.</summary>
public sealed record PersonImage(string ObjectKey, string ContentType);
