using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Application.Puzzles;
using GuessWho.Catalog.Contracts;
using GuessWho.SharedKernel;
using GuessWho.SharedKernel.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GuessWho.Catalog.Infrastructure.Endpoints;

/// <summary>Catalog administration: people, their Wikipedia knowledge and photos, and the puzzle schedule.</summary>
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
        persons.MapPut("/{id:guid}", UpdatePerson);
        persons.MapDelete("/{id:guid}", DeletePerson);
        persons.MapGet("/{id:guid}/image", GetImage);
        // No Accepts() metadata: it would reject other media types with a bare 415 before the handler
        // can answer with the person_image.unsupported_type problem.
        persons.MapPut("/{id:guid}/image", UploadImage)
            .WithDescription("Replaces the photo. The body is the raw image; Content-Type must be image/jpeg, image/png or image/webp.");
        persons.MapGet("/{id:guid}/knowledge", GetKnowledge);
        persons.MapPost("/{id:guid}/knowledge/refresh", RefreshKnowledge);

        var puzzles = admin.MapGroup("/puzzles");
        puzzles.MapGet("/", ListPuzzles);
        puzzles.MapPut("/{date}", SchedulePuzzle);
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

    private static async Task<Results<Ok<KnowledgeImportResult>, ProblemHttpResult>> RefreshKnowledge(
        Guid id, PersonKnowledgeImporter importer, CancellationToken cancellationToken)
    {
        var result = await importer.ImportAsync(id, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error.ToProblem();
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
}
