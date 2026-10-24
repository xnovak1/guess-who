using System.Text;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Caching;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GuessWho.Catalog.Application.Persons;

/// <summary>
/// Imports the Wikipedia article of a person as plain-text knowledge into object storage, together with a compact
/// JSON summary of it that the answer engine reads. People without a photo also get the lead image of the article.
/// </summary>
public sealed partial class PersonKnowledgeImporter(
    IPersonRepository persons,
    ICatalogUnitOfWork unitOfWork,
    IObjectStore storage,
    IWikipediaClient wikipedia,
    IKnowledgeSummarizer summarizer,
    CatalogCache cache,
    IClock clock,
    IOptions<CatalogOptions> options,
    ILogger<PersonKnowledgeImporter> logger)
{
    private const string TextContentType = "text/plain; charset=utf-8";
    private const string JsonContentType = "application/json; charset=utf-8";

    /// <summary>
    /// Downloads the article, stores it and summarizes it. The article is saved before summarizing, so a failed or
    /// interrupted summary never loses it: any previous summary stays in use, and the result carries the error.
    /// </summary>
    public async Task<Result<KnowledgeImportResult>> ImportAsync(Guid personId, CancellationToken cancellationToken)
    {
        var person = await persons.GetAsync(personId, cancellationToken);
        if (person is null)
        {
            return PersonErrors.NotFound;
        }

        var article = await wikipedia.GetArticleAsync(person.Article, cancellationToken);
        if (article.IsFailure)
        {
            LogImportFailed(personId, person.Article.Url, article.Error.Code);
            return article.Error;
        }

        var text = article.Value.Text;
        var exceedsLimit = text.Length > options.Value.MaxKnowledgeChars;
        if (exceedsLimit)
        {
            LogKnowledgeTooLong(personId, text.Length, options.Value.MaxKnowledgeChars);
        }

        var key = ObjectKeys.Knowledge(person.Id, article.Value.RevisionId);
        await PutTextAsync(key, text, TextContentType, cancellationToken);

        var staleKnowledgeKey = person.AttachKnowledge(key, article.Value.RevisionId, text.Length, clock.UtcNow);
        var imageImported = person.Image is null && await TryImportLeadImageAsync(person, cancellationToken);

        await SaveAsync(person, cancellationToken);
        await DeleteAllAsync([staleKnowledgeKey], cancellationToken);

        var summary = await SummarizeAsync(person, text, article.Value.RevisionId, cancellationToken);
        if (summary.IsSuccess)
        {
            await SaveAsync(person, cancellationToken);
            await DeleteAllAsync([summary.Value.StaleKey], cancellationToken);
        }

        return new KnowledgeImportResult(
            article.Value.RevisionId,
            text.Length,
            imageImported,
            exceedsLimit,
            summary.IsSuccess ? summary.Value.Length : null,
            summary.IsFailure ? summary.Error : null);
    }

    /// <summary>Creates the summary again from the article already in storage, without contacting Wikipedia.</summary>
    public async Task<Result<KnowledgeSummaryResult>> SummarizeAsync(Guid personId, CancellationToken cancellationToken)
    {
        var person = await persons.GetAsync(personId, cancellationToken);
        if (person is null)
        {
            return PersonErrors.NotFound;
        }

        var text = await KnowledgeReader.ReadAsync(storage, person, cancellationToken);
        if (person.Knowledge is null || text is null)
        {
            return PersonErrors.KnowledgeMissing;
        }

        var summary = await SummarizeAsync(person, text, person.Knowledge.RevisionId, cancellationToken);
        if (summary.IsFailure)
        {
            return summary.Error;
        }

        await SaveAsync(person, cancellationToken);
        await DeleteAllAsync([summary.Value.StaleKey], cancellationToken);

        return new KnowledgeSummaryResult(person.Knowledge.RevisionId, summary.Value.Length);
    }

    /// <summary>Summarizes, stores and attaches the summary; the caller saves the person.</summary>
    private async Task<Result<(int Length, string? StaleKey)>> SummarizeAsync(
        Person person, string text, long revisionId, CancellationToken cancellationToken)
    {
        var summary = await summarizer.SummarizeAsync(person.DisplayName, text, cancellationToken);
        if (summary.IsFailure)
        {
            LogSummaryFailed(person.Id, summary.Error.Code);
            return summary.Error;
        }

        var key = ObjectKeys.Summary(person.Id, revisionId);
        await PutTextAsync(key, summary.Value, JsonContentType, cancellationToken);
        var staleKey = person.AttachSummary(
            new PersonKnowledgeSummary(key, revisionId, summary.Value.Length, clock.UtcNow));

        LogSummarized(person.Id, text.Length, summary.Value.Length);
        return (summary.Value.Length, staleKey);
    }

    /// <summary>
    /// Saves the person and drops what the game cached of them; a new summary of the same revision keeps its
    /// object key, so the cache cannot tell by the key.
    /// </summary>
    private async Task SaveAsync(Person person, CancellationToken cancellationToken)
    {
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await cache.InvalidatePersonAsync(person.Id, cancellationToken);
    }

    private async Task PutTextAsync(string key, string text, string contentType, CancellationToken cancellationToken)
    {
        await using var content = new MemoryStream(Encoding.UTF8.GetBytes(text));
        await storage.PutAsync(key, content, contentType, cancellationToken);
    }

    private async Task DeleteAllAsync(IEnumerable<string?> keys, CancellationToken cancellationToken)
    {
        foreach (var key in keys.OfType<string>())
        {
            await storage.DeleteAsync(key, cancellationToken);
        }
    }

    private async Task<bool> TryImportLeadImageAsync(Person person, CancellationToken cancellationToken)
    {
        var image = await wikipedia.GetLeadImageAsync(person.Article, cancellationToken);
        var extension = image.IsSuccess ? ImageTypes.ExtensionFor(image.Value.ContentType) : null;
        if (extension is null)
        {
            LogNoLeadImage(person.Id, image.IsFailure ? image.Error.Code : "unsupported_type");
            return false;
        }

        var key = ObjectKeys.Image(person.Id, extension);
        var contentType = ImageTypes.Normalize(image.Value.ContentType);
        await using (var content = new MemoryStream(image.Value.Content))
        {
            await storage.PutAsync(key, content, contentType, cancellationToken);
        }

        person.AttachImage(new PersonImage(key, contentType));
        return true;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Importing knowledge of person {PersonId} from {ArticleUrl} failed: {ErrorCode}")]
    private partial void LogImportFailed(Guid personId, Uri articleUrl, string errorCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Knowledge of person {PersonId} has {Length} characters, more than the recommended {Limit}; summarizing it is expensive")]
    private partial void LogKnowledgeTooLong(Guid personId, int length, int limit);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Summarizing the knowledge of person {PersonId} failed: {ErrorCode}")]
    private partial void LogSummaryFailed(Guid personId, string errorCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "Summarized the knowledge of person {PersonId}: {KnowledgeLength} -> {SummaryLength} characters")]
    private partial void LogSummarized(Guid personId, int knowledgeLength, int summaryLength);

    [LoggerMessage(Level = LogLevel.Information, Message = "No lead image imported for person {PersonId}: {Reason}")]
    private partial void LogNoLeadImage(Guid personId, string reason);
}
