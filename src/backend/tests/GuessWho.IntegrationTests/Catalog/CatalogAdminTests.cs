using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json;
using System.Text.Json.Serialization;
using GuessWho.Catalog.Application.Abstractions;
using GuessWho.Catalog.Application.Imports;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Application.Puzzles;
using GuessWho.Catalog.Contracts;
using GuessWho.Catalog.Domain.Imports;
using GuessWho.Catalog.Domain.Persons;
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

    /// <summary>Creates a person and waits for their background import to finish.</summary>
    private Task<PersonChangeResult> CreatePersonAsync(string? title = null, string name = "Test Person") =>
        AdminCatalog.CreatePersonAsync(_admin, new PersonInput(name, ["Alias"], "en", title ?? UniqueTitle()), Ct);

    /// <summary>Posts to an endpoint that queues a job, checks it is accepted and waits for the job to finish.</summary>
    private async Task<ImportJobDetails> QueueAndWaitAsync(string url)
    {
        var response = await _admin.PostAsync(new Uri(url, UriKind.Relative), null, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        var job = (await response.Content.ReadFromJsonAsync<ImportJobDetails>(Json, Ct))!;
        response.Headers.Location!.ToString().ShouldBe($"{AdminCatalog.ImportJobs}/{job.Id}");
        return await AdminCatalog.WaitForJobAsync(_admin, job.Id, Ct);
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
        created.Import!.Status.ShouldBe(ImportJobStatus.Succeeded);
        created.Import.Error.ShouldBeNull();
        created.Person.Import.ShouldBe(created.Import);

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
        var created = await AdminCatalog.WaitForImportAsync(
            _admin, (await response.Content.ReadFromJsonAsync<PersonChangeResult>(Json, Ct))!, Ct);
        created.Person.WikipediaTitle.ShouldBe(title);
        created.Person.Aliases.ShouldBe(["W. Person"]);
        created.Person.IsPlayable.ShouldBeTrue();
        created.Person.HasImage.ShouldBeTrue();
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
        created.Import!.Status.ShouldBe(ImportJobStatus.Failed);
        created.Import.Error!.Code.ShouldBe("wikipedia.article_not_found");
        (await _admin.GetAsync(new Uri($"{Persons}/{created.Person.Id}", UriKind.Relative), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SummaryFailure_KeepsArticle_PersonIsNotPlayableUntilSummarized()
    {
        var name = $"Unsummarized {Guid.NewGuid():N}";
        factory.Summarizer.SetFailing(name);

        var created = await CreatePersonAsync(name: name);

        created.Import!.Status.ShouldBe(ImportJobStatus.Failed);
        created.Import.Error!.Code.ShouldBe("knowledge_summary.timeout");
        created.Person.Knowledge.ShouldNotBeNull();
        created.Person.Summary.ShouldBeNull();
        created.Person.IsPlayable.ShouldBeFalse();
        (await _admin.GetAsync(new Uri($"{Persons}/{created.Person.Id}/knowledge/summary", UriKind.Relative), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var failed = await QueueAndWaitAsync($"{Persons}/{created.Person.Id}/knowledge/summarize");
        failed.Kind.ShouldBe(ImportJobKind.Summarize);
        failed.Error!.Code.ShouldBe("knowledge_summary.timeout");

        factory.Summarizer.SetFailing(name, false);
        var summarize = await QueueAndWaitAsync($"{Persons}/{created.Person.Id}/knowledge/summarize");

        summarize.Status.ShouldBe(ImportJobStatus.Succeeded);
        var person = (await _admin.GetFromJsonAsync<PersonDetails>($"{Persons}/{created.Person.Id}", Json, Ct))!;
        person.Summary!.RevisionId.ShouldBe(100);
        person.IsPlayable.ShouldBeTrue();
        person.Import!.Id.ShouldBe(summarize.Id);
    }

    [Fact]
    public async Task RefreshKnowledge_StoresLatestRevision()
    {
        var title = UniqueTitle();
        var created = await CreatePersonAsync(title);
        factory.Wikipedia.SetRevision(title, 101);

        var refresh = await QueueAndWaitAsync($"{Persons}/{created.Person.Id}/knowledge/refresh");

        refresh.Kind.ShouldBe(ImportJobKind.Import);
        refresh.Status.ShouldBe(ImportJobStatus.Succeeded);
        (await _admin.GetFromJsonAsync<PersonDetails>($"{Persons}/{created.Person.Id}", Json, Ct))!
            .Knowledge!.RevisionId.ShouldBe(101);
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
        (await QueueAndWaitAsync($"{Persons}/{id}/knowledge/summarize")).Status.ShouldBe(ImportJobStatus.Succeeded);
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

    [Fact]
    public async Task CreatePerson_AnswersBeforeTheImport_WhichRunsInTheBackground()
    {
        var title = UniqueTitle();
        var name = $"Slow {Guid.NewGuid():N}";
        var held = factory.Wikipedia.Hold(title);

        var response = await _admin.PostAsJsonAsync(Persons, new PersonInput(name, [], "en", title), Json, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var created = (await response.Content.ReadFromJsonAsync<PersonChangeResult>(Json, Ct))!;
        created.Import!.Kind.ShouldBe(ImportJobKind.Import);
        created.Import.Status.ShouldBe(ImportJobStatus.Queued);
        created.Person.IsPlayable.ShouldBeFalse();

        var row = await OverviewRowAsync(name);
        row.Import!.Status.ShouldBeOneOf(ImportJobStatus.Queued, ImportJobStatus.Running);

        held.SetResult();
        var done = await AdminCatalog.WaitForImportAsync(_admin, created, Ct);

        done.Import!.Status.ShouldBe(ImportJobStatus.Succeeded);
        done.Import.Attempts.ShouldBe(1);
        done.Person.IsPlayable.ShouldBeTrue();
        (await OverviewRowAsync(name)).Import!.Status.ShouldBe(ImportJobStatus.Succeeded);
    }

    [Fact]
    public async Task ImportEvents_StreamEveryStatusChange_AsServerSentEvents()
    {
        var title = UniqueTitle();
        using var events = await _admin.GetAsync(
            new Uri($"{AdminCatalog.ImportJobs}/events", UriKind.Relative), HttpCompletionOption.ResponseHeadersRead, Ct);
        events.StatusCode.ShouldBe(HttpStatusCode.OK);
        events.Content.Headers.ContentType!.MediaType.ShouldBe("text/event-stream");
        events.Headers.CacheControl!.NoCache.ShouldBeTrue();

        var created = await AdminCatalog.CreatePersonAsync(_admin, new PersonInput("Streamed Person", [], "en", title), Ct);

        // Other tests run at the same time; keep only this job's events.
        var received = new List<ImportJobDetails>();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        await using var stream = await events.Content.ReadAsStreamAsync(Ct);
        await foreach (var item in SseParser.Create(stream).EnumerateAsync(timeout.Token))
        {
            item.EventType.ShouldBe("import");
            var update = JsonSerializer.Deserialize<ImportJobDetails>(item.Data, Json)!;
            if (update.Id == created.Import!.Id)
            {
                received.Add(update);
            }

            if (update.Id == created.Import.Id && update.Status == ImportJobStatus.Succeeded)
            {
                break;
            }
        }

        received.Select(u => u.Status).ShouldBe([ImportJobStatus.Queued, ImportJobStatus.Running, ImportJobStatus.Succeeded]);
        received.ShouldAllBe(u => u.PersonId == created.Person.Id && u.Kind == ImportJobKind.Import);
    }

    [Fact]
    public async Task ImportEvents_RequireTheAdminRole()
    {
        using var user = factory.CreateClient(Roles.User);

        var response = await user.GetAsync(new Uri($"{AdminCatalog.ImportJobs}/events", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ImportJobs_SurviveARestart_AJobLeftRunningRunsAgain()
    {
        // A job that was running when the process stopped: stored as running, never finished.
        var person = Person.Create("Interrupted Person", [], WikipediaArticle.Create("en", UniqueTitle()).Value).Value;
        var job = PersonImportJob.Create(person.Id, ImportJobKind.Import, DateTimeOffset.UtcNow);
        job.Start(DateTimeOffset.UtcNow);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<IPersonRepository>().Add(person);
            scope.ServiceProvider.GetRequiredService<IImportJobRepository>().Add(job);
            await scope.ServiceProvider.GetRequiredService<ICatalogUnitOfWork>().SaveChangesAsync(Ct);
        }

        // A new app process on the same database picks it up on startup.
        await using var restarted = factory.WithWebHostBuilder(_ => { });
        using var admin = ApiFactory.CreateClientFor(restarted, Roles.Admin);
        var finished = await AdminCatalog.WaitForJobAsync(admin, job.Id, Ct);

        finished.Status.ShouldBe(ImportJobStatus.Succeeded);
        finished.Attempts.ShouldBe(2);
        (await admin.GetFromJsonAsync<PersonDetails>($"{Persons}/{person.Id}", Json, Ct))!.IsPlayable.ShouldBeTrue();
    }

    [Fact]
    public async Task UpdatePerson_WithANewArticle_QueuesAnImportOfIt()
    {
        var created = await CreatePersonAsync();
        var newTitle = UniqueTitle();
        factory.Wikipedia.SetRevision(newTitle, 205);

        var response = await _admin.PutAsJsonAsync(
            $"{Persons}/{created.Person.Id}", new PersonInput("Moved Person", [], "en", newTitle), Json, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var updated = await AdminCatalog.WaitForImportAsync(
            _admin, (await response.Content.ReadFromJsonAsync<PersonChangeResult>(Json, Ct))!, Ct);
        updated.Import!.Status.ShouldBe(ImportJobStatus.Succeeded);
        updated.Person.Knowledge!.RevisionId.ShouldBe(205);
        updated.Person.IsPlayable.ShouldBeTrue();
    }

    [Fact]
    public async Task ImportJob_UnknownId_IsNotFound()
    {
        var response = await _admin.GetAsync(new Uri($"{AdminCatalog.ImportJobs}/{Guid.NewGuid()}", UriKind.Relative), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ProblemCodeAsync(response)).ShouldBe("import_job.not_found");
    }

    /// <summary>The person's row in the dashboard's people table.</summary>
    private async Task<OverviewRow> OverviewRowAsync(string uniqueName)
    {
        var page = await _admin.GetFromJsonAsync<OverviewPage>(
            $"/api/catalog/admin/dashboard/persons?search={Uri.EscapeDataString(uniqueName)}", Json, Ct);
        return page!.Items.ShouldHaveSingleItem();
    }

    private sealed record OverviewPage(List<OverviewRow> Items, int Total);

    private sealed record OverviewRow(Guid Id, string DisplayName, ImportJobDetails? Import);
}
