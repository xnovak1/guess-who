using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.SharedKernel;

namespace GuessWho.Catalog.Application.Persons;

public sealed class PersonQueries(IPersonRepository persons, IObjectStore storage)
{
    public async Task<IReadOnlyList<PersonDetails>> ListAsync(CancellationToken cancellationToken) =>
        (await persons.ListAsync(cancellationToken)).Select(PersonDetails.From).ToList();

    public async Task<Result<PersonDetails>> GetAsync(Guid personId, CancellationToken cancellationToken)
    {
        var person = await persons.GetAsync(personId, cancellationToken);
        return person is null ? PersonErrors.NotFound : PersonDetails.From(person);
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
}

internal static class KnowledgeReader
{
    public static async Task<string?> ReadAsync(IObjectStore storage, Person person, CancellationToken cancellationToken)
    {
        if (person.Knowledge is null)
        {
            return null;
        }

        await using var stored = await storage.GetAsync(person.Knowledge.ObjectKey, cancellationToken);
        if (stored is null)
        {
            return null;
        }

        using var reader = new StreamReader(stored.Content);
        return await reader.ReadToEndAsync(cancellationToken);
    }
}
