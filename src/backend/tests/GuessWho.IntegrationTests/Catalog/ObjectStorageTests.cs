using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Amazon.S3;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Domain.Persons;
using GuessWho.Catalog.Infrastructure.Storage;
using GuessWho.IntegrationTests.Infrastructure;
using GuessWho.SharedKernel.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.Minio;

namespace GuessWho.IntegrationTests.Catalog;

/// <summary>Knowledge texts, summaries and photos in PostgreSQL, and the one-time move from S3.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class ObjectStorageTests(ApiFactory factory) : IAsyncLifetime
{
    // MinIO no longer publishes images to Docker Hub; Chainguard's build is a maintained drop-in.
    private const string MinioImage = "cgr.dev/chainguard/minio:latest";
    private const string Bucket = "guesswho-import";
    private const string Persons = "/api/catalog/admin/persons";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly MinioContainer _minio = new MinioBuilder(MinioImage).Build();

    private readonly HttpClient _admin = factory.CreateClient(Roles.Admin);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IObjectStore Store => factory.Services.GetRequiredService<IObjectStore>();

    public async ValueTask InitializeAsync() => await _minio.StartAsync();

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _minio.DisposeAsync();
    }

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

    [Fact]
    public async Task S3Import_OnStartup_CopiesMissingObjectsFromTheBucket()
    {
        // A person whose objects are still only in the old bucket: move them from PostgreSQL to MinIO.
        var person = await CreatePersonAsync();
        var keys = Keys(person);
        using var s3 = S3ObjectStore.CreateClient(S3Settings());
        var bucket = new S3ObjectStore(s3, Bucket);
        await bucket.EnsureBucketExistsAsync(Ct);
        var expected = new Dictionary<string, (byte[] Content, string ContentType)>();
        foreach (var key in keys)
        {
            expected[key] = (await ReadAsync(Store, key))!.Value;
            await PutAsync(bucket, key, expected[key].Content, expected[key].ContentType);
            await Store.DeleteAsync(key, Ct);
        }

        // Starting the app with the import enabled brings them back.
        await using (var importing = factory.WithWebHostBuilder(builder =>
        {
            var settings = S3Settings();
            builder.UseSetting("Catalog:S3Import:Enabled", "true");
            builder.UseSetting("Catalog:S3Import:ServiceUrl", settings.ServiceUrl);
            builder.UseSetting("Catalog:S3Import:AccessKey", settings.AccessKey);
            builder.UseSetting("Catalog:S3Import:SecretKey", settings.SecretKey);
            builder.UseSetting("Catalog:S3Import:BucketName", Bucket);
        }))
        {
            _ = importing.Services; // starts the host, which runs the import before serving
        }

        foreach (var key in keys)
        {
            var copied = (await ReadAsync(Store, key))!.Value;
            copied.Content.ShouldBe(expected[key].Content);
            copied.ContentType.ShouldBe(expected[key].ContentType);
            (await s3.GetObjectMetadataAsync(Bucket, key, Ct)).HttpStatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    private S3Options S3Settings() => new()
    {
        ServiceUrl = _minio.GetConnectionString(),
        AccessKey = _minio.GetAccessKey(),
        SecretKey = _minio.GetSecretKey(),
        BucketName = Bucket,
    };

    private async Task<Person> CreatePersonAsync()
    {
        var response = await _admin.PostAsJsonAsync(
            Persons, new PersonInput("Storage Person", [], "en", $"Storage_{Guid.NewGuid():N}"), Json, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = (await response.Content.ReadFromJsonAsync<PersonChangeResult>(Json, Ct))!;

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
