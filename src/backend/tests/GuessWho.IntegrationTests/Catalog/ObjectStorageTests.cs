using System.Net;
using System.Text;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.IntegrationTests.Infrastructure;
using GuessWho.SharedKernel.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GuessWho.IntegrationTests.Catalog;

/// <summary>Knowledge texts, summaries and photos stored in PostgreSQL.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class ObjectStorageTests(ApiFactory factory) : IDisposable
{
    private const string Persons = "/api/catalog/admin/persons";

    private readonly HttpClient _admin = factory.CreateClient(Roles.Admin);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IObjectStore Store => factory.Services.GetRequiredService<IObjectStore>();

    public void Dispose() => _admin.Dispose();

    [Fact]
    public async Task Store_PutsOverwritesReadsAndDeletes()
    {
        var person = await CreatePersonAsync();
        var key = $"images/{person.Id}/{Guid.NewGuid():N}.png";

        await PutAsync(Store, key, "first", "image/png");
        await PutAsync(Store, key, "second", "image/webp");

        var stored = (await ReadAsync(Store, key))!.Value;
        Encoding.UTF8.GetString(stored.Content).ShouldBe("second");
        stored.ContentType.ShouldBe("image/webp");

        await Store.DeleteAsync(key, Ct);
        (await Store.GetAsync(key, Ct)).ShouldBeNull();
        await Store.DeleteAsync(key, Ct); // deleting a missing object is not an error
    }

    [Fact]
    public async Task Store_RejectsObjectsOfUnknownPeople()
    {
        await Should.ThrowAsync<PostgresException>(() =>
            PutAsync(Store, $"knowledge/{Guid.NewGuid()}/1.txt", "text", "text/plain"));
        await Should.ThrowAsync<PostgresException>(() => PutAsync(Store, "not-a-person-key", "text", "text/plain"));
    }

    [Fact]
    public async Task DeletingAPerson_DeletesTheirObjects()
    {
        var person = await CreatePersonAsync();
        var keys = Keys(person);
        keys.Count.ShouldBe(3);

        (await _admin.DeleteAsync(new Uri($"{Persons}/{person.Id}", UriKind.Relative), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        foreach (var key in keys)
        {
            (await Store.GetAsync(key, Ct)).ShouldBeNull();
        }
    }

    private async Task<Person> CreatePersonAsync()
    {
        var created = await AdminCatalog.CreatePersonAsync(
            _admin, new PersonInput("Storage Person", [], "en", $"Storage_{Guid.NewGuid():N}"), Ct);

        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<IPersonRepository>().GetAsync(created.Person.Id, Ct))!;
    }

    private static List<string> Keys(Person person) =>
        new[] { person.Knowledge?.ObjectKey, person.Summary?.ObjectKey, person.Image?.ObjectKey }.OfType<string>().ToList();

    private static Task PutAsync(IObjectStore store, string key, string content, string contentType) =>
        PutAsync(store, key, Encoding.UTF8.GetBytes(content), contentType);

    private static async Task PutAsync(IObjectStore store, string key, byte[] content, string contentType)
    {
        await using var stream = new MemoryStream(content);
        await store.PutAsync(key, stream, contentType, Ct);
    }

    private static async Task<(byte[] Content, string ContentType)?> ReadAsync(IObjectStore store, string key)
    {
        await using var stored = await store.GetAsync(key, Ct);
        if (stored is null)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        await stored.Content.CopyToAsync(buffer, Ct);
        return (buffer.ToArray(), stored.ContentType);
    }
}
