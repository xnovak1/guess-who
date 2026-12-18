using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Imports;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.SharedKernel;

namespace GuessWho.Catalog.Application.Persons;

public sealed class PersonQueries(IPersonRepository persons, IImportJobRepository jobs, IObjectStore storage)
{
    public async Task<IReadOnlyList<PersonDetails>> ListAsync(CancellationToken cancellationToken) =>
        (await persons.ListAsync(cancellationToken)).Select(PersonDetails.From).ToList();

    public async Task<Result<PersonDetails>> GetAsync(Guid personId, CancellationToken cancellationToken)
    {
        var person = await persons.GetAsync(personId, cancellationToken);
        if (person is null)
        {
            return PersonErrors.NotFound;
        }

        var job = await jobs.GetLatestAsync(personId, cancellationToken);
        return PersonDetails.From(person, job is null ? null : ImportJobDetails.From(job));
    }

    public async Task<Result<ImportJobDetails>> GetImportJobAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(jobId, cancellationToken);
        return job is null ? ImportJobErrors.NotFound : ImportJobDetails.From(job);
    }

    public async Task<Result<string>> GetKnowledgeTextAsync(Guid personId, CancellationToken cancellationToken)
    {
        var person = await persons.GetAsync(personId, cancellationToken);
        if (person is null)
        {
            return PersonErrors.NotFound;
        }

        var text = await KnowledgeReader.ReadAsync(storage, person, cancellationToken);
        return text is null ? PersonErrors.KnowledgeMissing : text;
    }

    public async Task<Result<string>> GetKnowledgeSummaryAsync(Guid personId, CancellationToken cancellationToken)
    {
        var person = await persons.GetAsync(personId, cancellationToken);
        if (person is null)
        {
            return PersonErrors.NotFound;
        }

        var summary = await KnowledgeReader.ReadSummaryAsync(storage, person, cancellationToken);
        return summary is null ? PersonErrors.SummaryMissing : summary;
    }
}

internal static class KnowledgeReader
{
    /// <summary>The full knowledge text (the Wikipedia article).</summary>
    public static Task<string?> ReadAsync(IObjectStore storage, Person person, CancellationToken cancellationToken) =>
        ReadTextAsync(storage, person.Knowledge?.ObjectKey, cancellationToken);

    /// <summary>The compact JSON fact sheet the answer engine reads.</summary>
    public static Task<string?> ReadSummaryAsync(IObjectStore storage, Person person, CancellationToken cancellationToken) =>
        ReadTextAsync(storage, person.Summary?.ObjectKey, cancellationToken);

    private static async Task<string?> ReadTextAsync(IObjectStore storage, string? key, CancellationToken cancellationToken)
    {
        if (key is null)
        {
            return null;
        }

        await using var stored = await storage.GetAsync(key, cancellationToken);
        if (stored is null)
        {
            return null;
        }

        using var reader = new StreamReader(stored.Content);
        return await reader.ReadToEndAsync(cancellationToken);
    }
}
