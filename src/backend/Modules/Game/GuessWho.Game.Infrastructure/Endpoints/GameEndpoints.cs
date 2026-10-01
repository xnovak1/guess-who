using GuessWho.Game.Application;
using GuessWho.Game.Domain;
using GuessWho.SharedKernel.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GuessWho.Game.Infrastructure.Endpoints;

/// <summary>Today's game for the current (anonymous or signed-in) player.</summary>
internal static class GameEndpoints
{
    public const string ImagePath = "/api/game/today/image";

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var game = endpoints.MapGroup("/api/game/today")
            .WithTags("Game")
            .AddEndpointFilter(async (context, next) =>
            {
                // Game state is per player and changes with every question.
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(context);
            });

        game.MapGet("/", GetToday);
        game.MapPost("/questions", Ask).RequireRateLimiting(RateLimitPolicies.GameQuestions);
        game.MapGet("/image", GetImage);
    }

    private static async Task<Results<Ok<GameStateResponse>, ProblemHttpResult>> GetToday(
        HttpContext http, GameService game, CancellationToken cancellationToken)
    {
        var state = await game.GetTodayAsync(http.GetOrCreatePlayerId(), cancellationToken);
        return state.IsSuccess ? TypedResults.Ok(GameStateResponse.From(state.Value)) : state.Error.ToProblem();
    }

    private static async Task<Results<Ok<AskResponse>, ProblemHttpResult>> Ask(
        AskRequest request, HttpContext http, GameService game, CancellationToken cancellationToken)
    {
        var outcome = await game.AskAsync(http.GetOrCreatePlayerId(), request.Text, cancellationToken);
        return outcome.IsSuccess
            ? TypedResults.Ok(new AskResponse(outcome.Value.Question, GameStateResponse.From(outcome.Value.State)))
            : outcome.Error.ToProblem();
    }

    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> GetImage(
        HttpContext http, GameService game, CancellationToken cancellationToken)
    {
        if (http.GetPlayerId() is not { } playerId)
        {
            return GameErrors.NotSolved.ToProblem();
        }

        var image = await game.OpenSolvedImageAsync(playerId, cancellationToken);
        if (image.IsFailure)
        {
            return image.Error.ToProblem();
        }

        http.Response.RegisterForDisposeAsync(image.Value);
        return TypedResults.Stream(image.Value.Content, image.Value.ContentType);
    }

    internal sealed record AskRequest(string? Text);

    internal sealed record AskResponse(QuestionView Question, GameStateResponse State);

    /// <param name="Solution">The revealed person, only once guessed.</param>
    internal sealed record GameStateResponse(
        DateOnly Date,
        GameProgress Progress,
        IReadOnlyList<QuestionView> Questions,
        int QuestionsLeft,
        SolutionResponse? Solution)
    {
        public static GameStateResponse From(GameState state) => new(
            state.Date,
            state.Progress,
            state.Questions,
            state.QuestionsLeft,
            state.RevealedName is null ? null : new SolutionResponse(state.RevealedName, ImagePath));
    }

    internal sealed record SolutionResponse(string Name, string ImageUrl);
}
