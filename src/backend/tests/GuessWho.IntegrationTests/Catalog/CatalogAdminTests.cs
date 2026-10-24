using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Application.Puzzles;
using GuessWho.Catalog.Contracts;
using GuessWho.IntegrationTests.Infrastructure;
using GuessWho.SharedKernel.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace GuessWho.IntegrationTests.Catalog;

[Collection(ApiTestGroup.Name)]
public class CatalogAdminTests(ApiFactory factory)
{
    private const string Persons = "/api/catalog/admin/persons";
    private const string Puzzles = "/api/catalog/admin/puzzles";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    // Each test schedules its own far-future day so tests never share puzzle dates.
    private static int _nextDay;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly HttpClient _admin = factory.CreateClient(Roles.Admin);

    private static DateOnly UniqueFutureDate() => new DateOnly(2100, 1, 1).AddDays(Interlocked.Increment(ref _nextDay));

    private static string UniqueTitle() => $"Test_Person_{Guid.NewGuid():N}";

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private async Task<PersonChangeResult> CreatePersonAsync(string? title = null, string name = "Test Person")
    {
        var response = await _admin.PostAsJsonAsync(
            Persons, new PersonInput(name, ["Alias"], "en", title ?? UniqueTitle()), Json, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<PersonChangeResult>(Json, Ct))!;
    }

    private static async Task<string?> ProblemCodeAsync(HttpResponseMessage response)
    {
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(Json, Ct);
        return problem?.Extensions.TryGetValue("code", out var code) == true ? code?.ToString() : null;
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData(Roles.User, HttpStatusCode.Forbidden)]
    public async Task AdminEndpoints_RequireAdminRole(string? role, HttpStatusCode expected)
    {
        using var client = factory.CreateClient(role);

        var response = await client.GetAsync(new Uri(Persons, UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(expected);
    }

    [Fact]
    public async Task CreatePerson_ImportsWikipediaKnowledgeAndLeadImageIntoStorage()
    {
        var title = UniqueTitle();

        var created = await CreatePersonAsync(title, "Marie Curie");

        created.Person.DisplayName.ShouldBe("Marie Curie");
        created.Person.IsPlayable.ShouldBeTrue();
        created.Person.HasImage.ShouldBeTrue();
        created.Person.Knowledge!.RevisionId.ShouldBe(100);
        created.Person.Summary!.RevisionId.ShouldBe(100);
        created.Import!.ImageImported.ShouldBeTrue();
        created.Import.SummaryError.ShouldBeNull();
        created.ImportError.ShouldBeNull();

        var knowledge = await _admin.GetStringAsync(new Uri($"{Persons}/{created.Person.Id}/knowledge", UriKind.Relative), Ct);
        knowledge.ShouldBe(StubWikipediaClient.ArticleText(title, 100));

        var summary = await _admin.GetAsync(new Uri($"{Persons}/{created.Person.Id}/knowledge/summary", UriKind.Relative), Ct);
        summary.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
        using (var json = JsonDocument.Parse(await summary.Content.ReadAsStringAsync(Ct)))
        {
            json.RootElement.GetProperty("full_name").GetString().ShouldBe("Marie Curie");
        }

        // Other modules (the game) get the summary, never the whole article.
        using var scope = factory.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<ICatalogApi>().GetPersonKnowledgeAsync(created.Person.Id, Ct))
            .ShouldBe(await summary.Content.ReadAsStringAsync(Ct));

        var image = await _admin.GetAsync(new Uri($"{Persons}/{created.Person.Id}/image", UriKind.Relative), Ct);
        image.Content.Headers.ContentType!.MediaType.ShouldBe("image/png");
        (await image.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(StubWikipediaClient.LeadImage);
    }

    [Fact]
    public async Task CreatePersonFromWikipedia_StoresArticleTextAndPhoto_AndRejectsTheSameArticleTwice()
    {
        var title = UniqueTitle();
        var url = $"https://en.wikipedia.org/wiki/{title}";

        var response = await _admin.PostAsJsonAsync(
            $"{Persons}/from-wikipedia", new PersonFromWikipediaInput(url, "Wiki Person", ["W. Person"]), Json, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = (await response.Content.ReadFromJsonAsync<PersonChangeResult>(Json, Ct))!;
        created.Person.WikipediaTitle.ShouldBe(title);
        created.Person.Aliases.ShouldBe(["W. Person"]);
        created.Person.IsPlayable.ShouldBeTrue();
        created.Import!.ImageImported.ShouldBeTrue();
        (await _admin.GetStringAsync(new Uri($"{Persons}/{created.Person.Id}/knowledge", UriKind.Relative), Ct))
            .ShouldBe(StubWikipediaClient.ArticleText(title, 100));

        var duplicate = await _admin.PostAsJsonAsync($"{Persons}/from-wikipedia", new PersonFromWikipediaInput(url), Json, Ct);
        duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ProblemCodeAsync(duplicate)).ShouldBe("person.already_exists");

        var invalid = await _admin.PostAsJsonAsync(
            $"{Persons}/from-wikipedia", new PersonFromWikipediaInput("https://example.com/wiki/X"), Json, Ct);
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ProblemCodeAsync(invalid)).ShouldBe("person.wikipedia_url_invalid");
    }

    [Fact]
    public async Task CreatePerson_WithInvalidTitle_ReturnsValidationProblem()
    {
        var response = await _admin.PostAsJsonAsync(Persons, new PersonInput("X", [], "en", "a|b"), Json, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ProblemCodeAsync(response)).ShouldBe("person.wikipedia_title_invalid");
    }

    [Fact]
    public async Task CreatePerson_WithMissingArticle_IsSavedButNotPlayable()
    {
        var title = UniqueTitle();
        factory.Wikipedia.SetMissing(title);

        var created = await CreatePersonAsync(title);

        created.Person.IsPlayable.ShouldBeFalse();
        created.ImportError!.Code.ShouldBe("wikipedia.article_not_found");
        (await _admin.GetAsync(new Uri($"{Persons}/{created.Person.Id}", UriKind.Relative), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SummaryFailure_KeepsArticle_PersonIsNotPlayableUntilSummarized()
    {
        var name = $"Unsummarized {Guid.NewGuid():N}";
        factory.Summarizer.SetFailing(name);

        var created = await CreatePersonAsync(name: name);

        created.ImportError.ShouldBeNull();
        created.Import!.SummaryError!.Code.ShouldBe("knowledge_summary.timeout");
        created.Person.Knowledge.ShouldNotBeNull();
        created.Person.Summary.ShouldBeNull();
        created.Person.IsPlayable.ShouldBeFalse();
        (await _admin.GetAsync(new Uri($"{Persons}/{created.Person.Id}/knowledge/summary", UriKind.Relative), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var failed = await _admin.PostAsync(
            new Uri($"{Persons}/{created.Person.Id}/knowledge/summarize", UriKind.Relative), null, Ct);
        (await ProblemCodeAsync(failed)).ShouldBe("knowledge_summary.timeout");

        factory.Summarizer.SetFailing(name, false);
        var summarize = await _admin.PostAsync(
            new Uri($"{Persons}/{created.Person.Id}/knowledge/summarize", UriKind.Relative), null, Ct);

        summarize.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await summarize.Content.ReadFromJsonAsync<KnowledgeSummaryResult>(Json, Ct))!.RevisionId.ShouldBe(100);
        var person = (await _admin.GetFromJsonAsync<PersonDetails>($"{Persons}/{created.Person.Id}", Json, Ct))!;
        person.Summary.ShouldNotBeNull();
        person.IsPlayable.ShouldBeTrue();
    }

    [Fact]
    public async Task RefreshKnowledge_StoresLatestRevision()
    {
        var title = UniqueTitle();
        var created = await CreatePersonAsync(title);
        factory.Wikipedia.SetRevision(title, 101);

        var refresh = await _admin.PostAsync(
            new Uri($"{Persons}/{created.Person.Id}/knowledge/refresh", UriKind.Relative), null, Ct);

        refresh.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await refresh.Content.ReadFromJsonAsync<KnowledgeImportResult>(Json, Ct))!.RevisionId.ShouldBe(101);
        (await _admin.GetStringAsync(new Uri($"{Persons}/{created.Person.Id}/knowledge", UriKind.Relative), Ct))
            .ShouldBe(StubWikipediaClient.ArticleText(title, 101));
    }

    [Fact]
    public async Task UploadImage_ReplacesThePhoto_AndRejectsUnsupportedTypes()
    {
        var created = await CreatePersonAsync();
        var imageUrl = new Uri($"{Persons}/{created.Person.Id}/image", UriKind.Relative);
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

        using var jpegContent = new ByteArrayContent(jpeg);
        jpegContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        (await _admin.PutAsync(imageUrl, jpegContent, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var image = await _admin.GetAsync(imageUrl, Ct);
        image.Content.Headers.ContentType!.MediaType.ShouldBe("image/jpeg");
        (await image.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(jpeg);

        using var gif = new ByteArrayContent([0x47, 0x49, 0x46]);
        gif.Headers.ContentType = new MediaTypeHeaderValue("image/gif");
        var rejected = await _admin.PutAsync(imageUrl, gif, Ct);
        rejected.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ProblemCodeAsync(rejected)).ShouldBe("person_image.unsupported_type");
    }

    [Fact]
    public async Task UpdatePerson_CanDeactivate()
    {
        var created = await CreatePersonAsync();
        var input = new PersonInput("Renamed", [], "en", created.Person.WikipediaTitle, IsActive: false);

        var response = await _admin.PutAsJsonAsync($"{Persons}/{created.Person.Id}", input, Json, Ct);

        var updated = (await response.Content.ReadFromJsonAsync<PersonChangeResult>(Json, Ct))!.Person;
        updated.DisplayName.ShouldBe("Renamed");
        updated.IsActive.ShouldBeFalse();
        updated.IsPlayable.ShouldBeFalse();
    }

    [Fact]
    public async Task SchedulePuzzle_IsListedAndServedToOtherModules_AndBlocksDeletingThePerson()
    {
        var created = await CreatePersonAsync(name: "Scheduled Person");
        var date = UniqueFutureDate();

        var schedule = await _admin.PutAsJsonAsync($"{Puzzles}/{Iso(date)}", new { personId = created.Person.Id }, Json, Ct);
        schedule.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var listed = await _admin.GetFromJsonAsync<List<ScheduledPuzzle>>(
            $"{Puzzles}?from={Iso(date)}&to={Iso(date)}", Json, Ct);
        listed.ShouldBe([new ScheduledPuzzle(date, created.Person.Id, "Scheduled Person")]);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var puzzle = await scope.ServiceProvider.GetRequiredService<ICatalogApi>().GetPuzzleAsync(date, Ct);
            puzzle!.PersonId.ShouldBe(created.Person.Id);
            puzzle.Aliases.ShouldBe(["Alias"]);
        }

        var delete = await _admin.DeleteAsync(new Uri($"{Persons}/{created.Person.Id}", UriKind.Relative), Ct);
        delete.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ProblemCodeAsync(delete)).ShouldBe("person.used_in_puzzles");
    }

    [Fact]
    public async Task ChangesToAPerson_AndTheSchedule_ReachTheGameRightAway_ThoughItIsCached()
    {
        var created = await CreatePersonAsync(name: "Cached Person");
        var id = created.Person.Id;
        var date = UniqueFutureDate();
        (await _admin.PutAsJsonAsync($"{Puzzles}/{Iso(date)}", new { personId = id }, Json, Ct)).EnsureSuccessStatusCode();

        (await CatalogAsync(c => c.GetPuzzleAsync(date, Ct)))!.DisplayName.ShouldBe("Cached Person");
        (await CatalogAsync(c => c.GetPersonKnowledgeAsync(id, Ct)))!.ShouldContain("Cached Person");
        (await CatalogAsync(c => ReadImageAsync(c, id))).ShouldBe(StubWikipediaClient.LeadImage);

        // Renaming keeps the article, so summarizing again rewrites the summary under the same object key.
        (await _admin.PutAsJsonAsync(
            $"{Persons}/{id}", new PersonInput("Renamed Person", ["Alias"], "en", created.Person.WikipediaTitle), Json, Ct))
            .EnsureSuccessStatusCode();
        (await _admin.PostAsync(new Uri($"{Persons}/{id}/knowledge/summarize", UriKind.Relative), null, Ct))
            .EnsureSuccessStatusCode();
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 4, 5, 6];
        using (var photo = new ByteArrayContent(jpeg))
        {
            photo.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            (await _admin.PutAsync(new Uri($"{Persons}/{id}/image", UriKind.Relative), photo, Ct)).EnsureSuccessStatusCode();
        }

        (await CatalogAsync(c => c.GetPuzzleAsync(date, Ct)))!.DisplayName.ShouldBe("Renamed Person");
        (await CatalogAsync(c => c.GetPersonKnowledgeAsync(id, Ct)))!.ShouldContain("Renamed Person");
        (await CatalogAsync(c => ReadImageAsync(c, id))).ShouldBe(jpeg);

        var other = await CreatePersonAsync(name: "Rescheduled Person");
        (await _admin.PutAsJsonAsync($"{Puzzles}/{Iso(date)}", new { personId = other.Person.Id }, Json, Ct))
            .EnsureSuccessStatusCode();

        (await CatalogAsync(c => c.GetPuzzleAsync(date, Ct)))!.PersonId.ShouldBe(other.Person.Id);
    }

    /// <summary>Calls the catalog in a scope of its own, like a request of the game does.</summary>
    private async Task<T> CatalogAsync<T>(Func<ICatalogApi, Task<T>> call)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await call(scope.ServiceProvider.GetRequiredService<ICatalogApi>());
    }

    private static async Task<byte[]> ReadImageAsync(ICatalogApi catalog, Guid personId)
    {
        await using var image = await catalog.OpenPersonImageAsync(personId, Ct);
        image.ShouldNotBeNull();
        using var buffer = new MemoryStream();
        await image.Content.CopyToAsync(buffer, Ct);
        return buffer.ToArray();
    }

    [Fact]
    public async Task SchedulePuzzle_InThePast_IsRejected()
    {
        var created = await CreatePersonAsync();

        var response = await _admin.PutAsJsonAsync($"{Puzzles}/2000-01-01", new { personId = created.Person.Id }, Json, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ProblemCodeAsync(response)).ShouldBe("puzzle.date_in_past");
    }

    [Fact]
    public async Task UnscheduledDay_IsResolvedOnceAndThenStable()
    {
        await CreatePersonAsync();
        var date = UniqueFutureDate();

        await using var scope = factory.Services.CreateAsyncScope();
        var catalog = scope.ServiceProvider.GetRequiredService<ICatalogApi>();

        var first = await catalog.GetPuzzleAsync(date, Ct);
        await CreatePersonAsync();
        var second = await catalog.GetPuzzleAsync(date, Ct);

        first.ShouldNotBeNull();
        second!.PersonId.ShouldBe(first.PersonId);
        (await catalog.GetPersonKnowledgeAsync(first.PersonId, Ct)).ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task DeletePerson_RemovesIt()
    {
        var created = await CreatePersonAsync();

        (await _admin.DeleteAsync(new Uri($"{Persons}/{created.Person.Id}", UriKind.Relative), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _admin.GetAsync(new Uri($"{Persons}/{created.Person.Id}", UriKind.Relative), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
