using System.Text;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GuessWho.Catalog.Application.Persons;

/// <summary>
/// Imports the Wikipedia article of a person as plain-text knowledge into object storage.
/// People without a photo also get the lead image of the article.
/// </summary>
public sealed partial class PersonKnowledgeImporter(
    IPersonRepository persons,
    ICatalogUnitOfWork unitOfWork,
    IObjectStore storage,
    IWikipediaClient wikipedia,
    IClock clock,
    IOptions<CatalogOptions> options,
    ILogger<PersonKnowledgeImporter> logger)
{
    private const string TextContentType = "text/plain; charset=utf-8";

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
        await using (var content = new MemoryStream(Encoding.UTF8.GetBytes(text)))
        {
            await storage.PutAsync(key, content, TextContentType, cancellationToken);
        }

        var staleKnowledgeKey = person.AttachKnowledge(key, article.Value.RevisionId, text.Length, clock.UtcNow);
        var imageImported = person.Image is null && await TryImportLeadImageAsync(person, cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (staleKnowledgeKey is not null)
        {
            await storage.DeleteAsync(staleKnowledgeKey, cancellationToken);
        }

        return new KnowledgeImportResult(article.Value.RevisionId, text.Length, imageImported, exceedsLimit);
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Knowledge of person {PersonId} has {Length} characters, more than the recommended {Limit}; answers about this person will be expensive")]
    private partial void LogKnowledgeTooLong(Guid personId, int length, int limit);

    [LoggerMessage(Level = LogLevel.Information, Message = "No lead image imported for person {PersonId}: {Reason}")]
    private partial void LogNoLeadImage(Guid personId, string reason);
}
