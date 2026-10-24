using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Caching;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GuessWho.Catalog.Application.Persons;

/// <summary>Admin use cases that change people in the catalog.</summary>
public sealed partial class PersonCommands(
    IPersonRepository persons,
    IDailyPuzzleRepository puzzles,
    ICatalogUnitOfWork unitOfWork,
    IObjectStore storage,
    PersonKnowledgeImporter importer,
    CatalogCache cache,
    IOptions<CatalogOptions> options,
    ILogger<PersonCommands> logger)
{
    public async Task<Result<PersonChangeResult>> CreateAsync(PersonInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var article = WikipediaArticle.Create(input.WikipediaLanguage, input.WikipediaTitle);
        if (article.IsFailure)
        {
            return article.Error;
        }

        var person = Person.Create(input.DisplayName, input.Aliases, article.Value);
        if (person.IsFailure)
        {
            return person.Error;
        }

        if (!input.IsActive)
        {
            person.Value.Deactivate();
        }

        persons.Add(person.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return await ImportAndDescribeAsync(person.Value, cancellationToken);
    }

    /// <summary>
    /// Adds a person from the link of their Wikipedia article, then stores the article text and its lead photo.
    /// </summary>
    public async Task<Result<PersonChangeResult>> CreateFromWikipediaAsync(
        PersonFromWikipediaInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var article = WikipediaArticle.FromUrl(input.WikipediaUrl);
        if (article.IsFailure)
        {
            return article.Error;
        }

        var existing = await persons.ListAsync(cancellationToken);
        if (existing.Any(p => p.Article == article.Value))
        {
            return PersonErrors.AlreadyExists;
        }

        var displayName = string.IsNullOrWhiteSpace(input.DisplayName) ? article.Value.SuggestedName : input.DisplayName;
        return await CreateAsync(
            new PersonInput(displayName, input.Aliases ?? [], article.Value.Language, article.Value.Title, input.IsActive),
            cancellationToken);
    }

    public async Task<Result<PersonChangeResult>> UpdateAsync(
        Guid personId, PersonInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var person = await persons.GetAsync(personId, cancellationToken);
        if (person is null)
        {
            return PersonErrors.NotFound;
        }

        var article = WikipediaArticle.Create(input.WikipediaLanguage, input.WikipediaTitle);
        if (article.IsFailure)
        {
            return article.Error;
        }

        var update = person.Update(input.DisplayName, input.Aliases, article.Value);
        if (update.IsFailure)
        {
            return update.Error;
        }

        if (input.IsActive)
        {
            person.Activate();
        }
        else
        {
            person.Deactivate();
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await cache.InvalidatePersonAsync(person.Id, cancellationToken);

        if (update.Value.Count > 0)
        {
            foreach (var staleKey in update.Value)
            {
                await DeleteQuietlyAsync(staleKey, cancellationToken);
            }

            return await ImportAndDescribeAsync(person, cancellationToken);
        }

        return new PersonChangeResult(PersonDetails.From(person), null, null);
    }

    public async Task<Result> DeleteAsync(Guid personId, CancellationToken cancellationToken)
    {
        var person = await persons.GetAsync(personId, cancellationToken);
        if (person is null)
        {
            return Result.Failure(PersonErrors.NotFound);
        }

        if (await puzzles.IsPersonScheduledAsync(personId, cancellationToken))
        {
            return Result.Failure(PersonErrors.UsedInPuzzles);
        }

        persons.Remove(person);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await cache.InvalidatePersonAsync(person.Id, cancellationToken);

        foreach (var key in new[] { person.Knowledge?.ObjectKey, person.Summary?.ObjectKey, person.Image?.ObjectKey }.OfType<string>())
        {
            await DeleteQuietlyAsync(key, cancellationToken);
        }

        return Result.Success();
    }

    public async Task<Result<PersonDetails>> UploadImageAsync(
        Guid personId, Stream content, string contentType, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);

        var person = await persons.GetAsync(personId, cancellationToken);
        if (person is null)
        {
            return PersonErrors.NotFound;
        }

        var extension = ImageTypes.ExtensionFor(contentType);
        if (extension is null)
        {
            return PersonImageErrors.UnsupportedType;
        }

        var bytes = await ReadLimitedAsync(content, options.Value.MaxImageBytes, cancellationToken);
        if (bytes is null)
        {
            return PersonImageErrors.TooLarge;
        }

        if (bytes.Length == 0)
        {
            return PersonImageErrors.Empty;
        }

        var key = ObjectKeys.Image(person.Id, extension);
        await using (var buffer = new MemoryStream(bytes))
        {
            await storage.PutAsync(key, buffer, ImageTypes.Normalize(contentType), cancellationToken);
        }

        var previousKey = person.AttachImage(new PersonImage(key, ImageTypes.Normalize(contentType)));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await cache.InvalidatePersonAsync(person.Id, cancellationToken);

        if (previousKey is not null)
        {
            await DeleteQuietlyAsync(previousKey, cancellationToken);
        }

        return PersonDetails.From(person);
    }

    private async Task<Result<PersonChangeResult>> ImportAndDescribeAsync(Person person, CancellationToken cancellationToken)
    {
        var import = await importer.ImportAsync(person.Id, cancellationToken);
        return new PersonChangeResult(
            PersonDetails.From(person),
            import.IsSuccess ? import.Value : null,
            import.IsFailure ? import.Error : null);
    }

    /// <summary>Reads the whole stream, or returns <c>null</c> when it is longer than <paramref name="limit"/>.</summary>
    private static async Task<byte[]?> ReadLimitedAsync(Stream content, long limit, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > limit)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    // Orphaned objects only waste space, so a failed cleanup must not fail the use case.
    private async Task DeleteQuietlyAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            await storage.DeleteAsync(key, cancellationToken);
        }
#pragma warning disable CA1031 // Cleanup is best effort.
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogCleanupFailed(exception, key);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete object {ObjectKey}")]
    private partial void LogCleanupFailed(Exception exception, string objectKey);
}
