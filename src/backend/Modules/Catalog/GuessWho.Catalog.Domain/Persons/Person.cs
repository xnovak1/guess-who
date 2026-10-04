using GuessWho.SharedKernel;

namespace GuessWho.Catalog.Domain.Persons;

/// <summary>A famous person that can be the daily puzzle.</summary>
public sealed class Person : Entity<Guid>
{
    public const int MaxNameLength = 200;
    public const int MaxAliases = 20;

    private Person(Guid id, string displayName, string[] aliases, WikipediaArticle article)
        : base(id)
    {
        DisplayName = displayName;
        Aliases = aliases;
        Article = article;
        IsActive = true;
    }

    // Used by EF Core.
    private Person()
        : base(Guid.Empty)
    {
        DisplayName = string.Empty;
        Aliases = [];
        Article = null!;
    }

    public string DisplayName { get; private set; }

    /// <summary>Alternative names that also count as a correct guess.</summary>
    public string[] Aliases { get; private set; }

    public WikipediaArticle Article { get; private set; }

    public PersonKnowledge? Knowledge { get; private set; }

    /// <summary>The compact fact sheet the answer engine reads; may lag behind <see cref="Knowledge"/>.</summary>
    public PersonKnowledgeSummary? Summary { get; private set; }

    public PersonImage? Image { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>Only active people with imported knowledge and its summary can be the daily puzzle.</summary>
    public bool IsPlayable => IsActive && Knowledge is not null && Summary is not null;

    public IReadOnlyList<string> AllNames => [DisplayName, .. Aliases];

    public static Result<Person> Create(string displayName, IEnumerable<string> aliases, WikipediaArticle article)
    {
        ArgumentNullException.ThrowIfNull(article);

        var names = NormalizeNames(displayName, aliases);
        if (names.IsFailure)
        {
            return names.Error;
        }

        return new Person(Guid.CreateVersion7(), names.Value.DisplayName, names.Value.Aliases, article);
    }

    /// <summary>
    /// Updates the editable details. Changing the article invalidates the imported knowledge and its summary;
    /// the result then carries their object keys so they can be removed.
    /// </summary>
    public Result<IReadOnlyList<string>> Update(string displayName, IEnumerable<string> aliases, WikipediaArticle article)
    {
        ArgumentNullException.ThrowIfNull(article);

        var names = NormalizeNames(displayName, aliases);
        if (names.IsFailure)
        {
            return Result.Failure<IReadOnlyList<string>>(names.Error);
        }

        DisplayName = names.Value.DisplayName;
        Aliases = names.Value.Aliases;

        IReadOnlyList<string> staleKeys = [];
        if (article != Article)
        {
            Article = article;
            staleKeys = new[] { Knowledge?.ObjectKey, Summary?.ObjectKey }.OfType<string>().ToArray();
            Knowledge = null;
            Summary = null;
        }

        return Result.Success(staleKeys);
    }

    /// <summary>Stores new knowledge and returns the object key of the replaced text, if any.</summary>
    public string? AttachKnowledge(string objectKey, long revisionId, int length, DateTimeOffset fetchedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);

        var previous = Knowledge?.ObjectKey;
        Knowledge = new PersonKnowledge(objectKey, revisionId, length, fetchedAt);
        return previous == objectKey ? null : previous;
    }

    /// <summary>Stores a new summary and returns the object key of the replaced summary, if any.</summary>
    public string? AttachSummary(PersonKnowledgeSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);

        var previous = Summary?.ObjectKey;
        Summary = summary;
        return previous == summary.ObjectKey ? null : previous;
    }

    /// <summary>Stores a new image and returns the object key of the replaced image, if any.</summary>
    public string? AttachImage(PersonImage image)
    {
        ArgumentNullException.ThrowIfNull(image);

        var previous = Image?.ObjectKey;
        Image = image;
        return previous == image.ObjectKey ? null : previous;
    }

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;

    private static Result<(string DisplayName, string[] Aliases)> NormalizeNames(
        string displayName, IEnumerable<string> aliases)
    {
        var name = (displayName ?? string.Empty).Trim();
        if (name.Length is 0 or > MaxNameLength)
        {
            return PersonErrors.DisplayNameInvalid;
        }

        var normalizedAliases = new List<string>();
        foreach (var alias in (aliases ?? []).Select(a => (a ?? string.Empty).Trim()).Where(a => a.Length > 0))
        {
            if (alias.Length > MaxNameLength)
            {
                return PersonErrors.AliasInvalid;
            }

            if (!alias.Equals(name, StringComparison.OrdinalIgnoreCase)
                && !normalizedAliases.Contains(alias, StringComparer.OrdinalIgnoreCase))
            {
                normalizedAliases.Add(alias);
            }
        }

        if (normalizedAliases.Count > MaxAliases)
        {
            return PersonErrors.TooManyAliases;
        }

        return (name, normalizedAliases.ToArray());
    }
}
