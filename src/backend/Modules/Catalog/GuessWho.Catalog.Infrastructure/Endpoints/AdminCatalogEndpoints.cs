using GuessWho.Catalog.Application.Dashboard;
using GuessWho.Catalog.Application.Imports;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Application.Puzzles;
using GuessWho.Catalog.Application.Recommendations;
using GuessWho.Catalog.Contracts;
using GuessWho.Catalog.Domain.Imports;
using GuessWho.SharedKernel;
using GuessWho.SharedKernel.Infrastructure;
using GuessWho.SharedKernel.Paging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GuessWho.Catalog.Infrastructure.Endpoints;

/// <summary>
/// Catalog administration: people, their Wikipedia knowledge and photos, the background import jobs and the
/// puzzle schedule.
/// </summary>
internal static class AdminCatalogEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var admin = endpoints.MapGroup("/api/catalog/admin")
            .WithTags("Catalog administration")
            .RequireAuthorization(Policies.Admin);

        var persons = admin.MapGroup("/persons");
        persons.MapGet("/", ListPersons);
        persons.MapGet("/{id:guid}", GetPerson);
        persons.MapPost("/", CreatePerson);
        persons.MapPost("/from-wikipedia", CreatePersonFromWikipedia)
            .WithDescription("Adds a person from a Wikipedia article link and queues the import of the article text, its summary and the lead photo. Answers at once; the import runs in the background.");
        persons.MapPost("/recommendations", RecommendPersons)
            .WithDescription("Suggests up to 50 famous people from many fields who are not in the catalog yet, each with an English Wikipedia article that was checked to exist. Nothing is saved.");
        persons.MapPost("/recommendations/import", ImportRecommendations)
            .WithDescription("Adds the accepted people (at most 50) and queues their imports. Answers with the outcome for each; one failing does not stop the others.");
        persons.MapPut("/{id:guid}", UpdatePerson);
        persons.MapDelete("/{id:guid}", DeletePerson);
        persons.MapGet("/{id:guid}/image", GetImage);
        // No Accepts() metadata: it would reject other media types with a bare 415 before the handler
        // can answer with the person_image.unsupported_type problem.
        persons.MapPut("/{id:guid}/image", UploadImage)
            .WithDescription("Replaces the photo. The body is the raw image; Content-Type must be image/jpeg, image/png or image/webp.");
        persons.MapGet("/{id:guid}/knowledge", GetKnowledge);
        persons.MapPost("/{id:guid}/knowledge/refresh", RefreshKnowledge)
            .WithDescription("Queues a background job that downloads the latest article revision, stores it and summarizes it again.");
        persons.MapGet("/{id:guid}/knowledge/summary", GetKnowledgeSummary)
            .WithDescription("The compact JSON fact sheet the answer engine reads.");
        persons.MapPost("/{id:guid}/knowledge/summarize", SummarizeKnowledge)
            .WithDescription("Queues a background job that creates the summary again from the stored article, without contacting Wikipedia.");

        var importJobs = admin.MapGroup("/import-jobs");
        importJobs.MapGet("/{id:guid}", GetImportJob);
        importJobs.MapGet("/events", ImportJobEvents.Stream)
            .WithDescription("Server-sent events: an 'import' event with the job each time an import job is queued, starts or finishes, and a 'heartbeat' event every 20 seconds.");

        var puzzles = admin.MapGroup("/puzzles");
        puzzles.MapGet("/", ListPuzzles);
        puzzles.MapPut("/{date}", SchedulePuzzle);

        // Read models of the admin dashboard; lists are filtered, sorted and paged on the server.
        var dashboard = admin.MapGroup("/dashboard");
        dashboard.MapGet("/today", GetToday);
        dashboard.MapGet("/persons", ListPersonOverview)
            .WithDescription("Sort by name, status, lastPlayed, nextPlanned or timesPlayed. Status: NotAssigned, Played, Planned or Today.");
        dashboard.MapGet("/games", ListGameDays)
            .WithDescription("Today, the upcoming days and (with includePast) past days. Sort by date, person, players, solved, solveRate or averageQuestions; without a sort, today comes first, then upcoming, then past days.");
    }

    private static readonly Error InvalidStatus = Error.Validation(
        "dashboard.invalid_status", "The status must be NotAssigned, Played, Planned or Today.");

    private static async Task<Ok<TodayOverview>> GetToday(DashboardService dashboard, CancellationToken cancellationToken) =>
        TypedResults.Ok(await dashboard.GetTodayAsync(cancellationToken));

    private static async Task<Results<Ok<PagedResult<PersonOverviewRow>>, ProblemHttpResult>> ListPersonOverview(
        DashboardService dashboard,
        CancellationToken cancellationToken,
        int? page = null,
        int? pageSize = null,
        string? sort = null,
        bool? desc = null,
        string? search = null,
        string? status = null,
        bool? active = null,
        bool? playable = null)
    {
        ScheduleStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<ScheduleStatus>(status, ignoreCase: true, out var value) || !Enum.IsDefined(value))
            {
                return InvalidStatus.ToProblem();
            }

            parsedStatus = value;
        }

        var result = await dashboard.GetPersonsAsync(
            new PersonOverviewFilter(search, parsedStatus, active, playable),
            PageRequest.Create(page, pageSize, sort, desc),
            cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error.ToProblem();
    }

    private static async Task<Results<Ok<PagedResult<GameDayRow>>, ProblemHttpResult>> ListGameDays(
        DashboardService dashboard,
        CancellationToken cancellationToken,
        int? page = null,
        int? pageSize = null,
        string? sort = null,
        bool? desc = null,
        bool? includePast = null,
        string? search = null,
        DateOnly? from = null,
        DateOnly? to = null)
    {
        var result = await dashboard.GetGamesAsync(
            new GameOverviewFilter(includePast ?? false, search, from, to),
            PageRequest.Create(page, pageSize, sort, desc),
            cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error.ToProblem();
    }

    private static async Task<Ok<IReadOnlyList<PersonDetails>>> ListPersons(
        PersonQueries queries, CancellationToken cancellationToken) =>
        TypedResults.Ok(await queries.ListAsync(cancellationToken));

    private static async Task<Results<Ok<PersonDetails>, ProblemHttpResult>> GetPerson(
        Guid id, PersonQueries queries, CancellationToken cancellationToken)
    {
        var person = await queries.GetAsync(id, cancellationToken);
        return person.IsSuccess ? TypedResults.Ok(person.Value) : person.Error.ToProblem();
    }

    private static async Task<Results<Created<PersonChangeResult>, ProblemHttpResult>> CreatePerson(
        PersonInput input, PersonCommands commands, CancellationToken cancellationToken)
    {
        var result = await commands.CreateAsync(input, cancellationToken);
        return result.IsSuccess
            ? TypedResults.Created($"/api/catalog/admin/persons/{result.Value.Person.Id}", result.Value)
            : result.Error.ToProblem();
    }

    private static async Task<Results<Created<PersonChangeResult>, ProblemHttpResult>> CreatePersonFromWikipedia(
        PersonFromWikipediaInput input, PersonCommands commands, CancellationToken cancellationToken)
    {
        var result = await commands.CreateFromWikipediaAsync(input, cancellationToken);
        return result.IsSuccess
            ? TypedResults.Created($"/api/catalog/admin/persons/{result.Value.Person.Id}", result.Value)
            : result.Error.ToProblem();
    }

    private static async Task<Results<Ok<IReadOnlyList<PersonRecommendation>>, ProblemHttpResult>> RecommendPersons(
        RecommendPersonsRequest request, PersonRecommendations recommendations, CancellationToken cancellationToken)
    {
        var result = await recommendations.RecommendAsync(request.Count, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error.ToProblem();
    }

    private static async Task<Results<Ok<IReadOnlyList<ImportRecommendationResult>>, ProblemHttpResult>> ImportRecommendations(
        ImportRecommendationsRequest request, PersonRecommendations recommendations, CancellationToken cancellationToken)
    {
        var result = await recommendations.ImportAsync(request, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error.ToProblem();
    }

    private static async Task<Results<Ok<PersonChangeResult>, ProblemHttpResult>> UpdatePerson(
        Guid id, PersonInput input, PersonCommands commands, CancellationToken cancellationToken)
    {
        var result = await commands.UpdateAsync(id, input, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error.ToProblem();
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeletePerson(
        Guid id, PersonCommands commands, CancellationToken cancellationToken)
    {
        var result = await commands.DeleteAsync(id, cancellationToken);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblem();
    }

    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> GetImage(
        Guid id, ICatalogApi catalog, CancellationToken cancellationToken)
    {
        var image = await catalog.OpenPersonImageAsync(id, cancellationToken);
        return image is null
            ? Domain.Persons.PersonErrors.ImageMissing.ToProblem()
            : TypedResults.Stream(image.Content, image.ContentType);
    }

    // The image is the raw request body; its media type comes from the Content-Type header.
    private static async Task<Results<Ok<PersonDetails>, ProblemHttpResult>> UploadImage(
        Guid id, HttpRequest request, PersonCommands commands, CancellationToken cancellationToken)
    {
        var result = await commands.UploadImageAsync(id, request.Body, request.ContentType ?? string.Empty, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error.ToProblem();
    }

    private static async Task<Results<ContentHttpResult, ProblemHttpResult>> GetKnowledge(
        Guid id, PersonQueries queries, CancellationToken cancellationToken)
    {
        var text = await queries.GetKnowledgeTextAsync(id, cancellationToken);
        return text.IsSuccess ? TypedResults.Text(text.Value, "text/plain; charset=utf-8") : text.Error.ToProblem();
    }

    private static Task<Results<Accepted<ImportJobDetails>, ProblemHttpResult>> RefreshKnowledge(
        Guid id, PersonCommands commands, CancellationToken cancellationToken) =>
        QueueImportAsync(id, ImportJobKind.Import, commands, cancellationToken);

    private static async Task<Results<ContentHttpResult, ProblemHttpResult>> GetKnowledgeSummary(
        Guid id, PersonQueries queries, CancellationToken cancellationToken)
    {
        var summary = await queries.GetKnowledgeSummaryAsync(id, cancellationToken);
        return summary.IsSuccess ? TypedResults.Text(summary.Value, "application/json; charset=utf-8") : summary.Error.ToProblem();
    }

    private static Task<Results<Accepted<ImportJobDetails>, ProblemHttpResult>> SummarizeKnowledge(
        Guid id, PersonCommands commands, CancellationToken cancellationToken) =>
        QueueImportAsync(id, ImportJobKind.Summarize, commands, cancellationToken);

    private static async Task<Results<Accepted<ImportJobDetails>, ProblemHttpResult>> QueueImportAsync(
        Guid personId, ImportJobKind kind, PersonCommands commands, CancellationToken cancellationToken)
    {
        var result = await commands.QueueImportAsync(personId, kind, cancellationToken);
        return result.IsSuccess
            ? TypedResults.Accepted($"/api/catalog/admin/import-jobs/{result.Value.Id}", result.Value)
            : result.Error.ToProblem();
    }

    private static async Task<Results<Ok<ImportJobDetails>, ProblemHttpResult>> GetImportJob(
        Guid id, PersonQueries queries, CancellationToken cancellationToken)
    {
        var job = await queries.GetImportJobAsync(id, cancellationToken);
        return job.IsSuccess ? TypedResults.Ok(job.Value) : job.Error.ToProblem();
    }

    private static async Task<Ok<IReadOnlyList<ScheduledPuzzle>>> ListPuzzles(
        DailyPuzzleService puzzles, IClock clock, CancellationToken cancellationToken, DateOnly? from = null, DateOnly? to = null)
    {
        var start = from ?? clock.Today;
        return TypedResults.Ok(await puzzles.ListAsync(start, to ?? start.AddDays(30), cancellationToken));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> SchedulePuzzle(
        DateOnly date, SchedulePuzzleRequest request, DailyPuzzleService puzzles, CancellationToken cancellationToken)
    {
        var result = await puzzles.ScheduleAsync(date, request.PersonId, cancellationToken);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblem();
    }

    internal sealed record SchedulePuzzleRequest(Guid PersonId);

    internal sealed record RecommendPersonsRequest(int Count);
}
