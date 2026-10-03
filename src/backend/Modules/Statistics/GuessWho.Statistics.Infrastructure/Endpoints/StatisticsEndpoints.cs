using GuessWho.SharedKernel;
using GuessWho.SharedKernel.Infrastructure;
using GuessWho.SharedKernel.Paging;
using GuessWho.Statistics.Application;
using GuessWho.Statistics.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GuessWho.Statistics.Infrastructure.Endpoints;

/// <summary>The signed-in player's statistics and how they compare with others.</summary>
internal static class StatisticsEndpoints
{
    private static readonly Error InvalidPeriod = Error.Validation(
        "stats.invalid_period", "The period must be today, week or all.");

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var stats = endpoints.MapGroup("/api/stats")
            .WithTags("Statistics")
            .RequireAuthorization()
            .AddEndpointFilter(async (context, next) =>
            {
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(context);
            });

        stats.MapGet("/me", GetMine);
        stats.MapGet("/compare", Compare);

        var admin = stats.MapGroup("/admin").RequireAuthorization(Policies.Admin);
        admin.MapGet("/overview", GetAdminOverview);
        admin.MapGet("/today/players", ListTodayPlayers)
            .WithDescription("Registered players who played today. Sort by username, solved or questions.");
    }

    private static async Task<Results<Ok<PagedResult<RegisteredPlayerResult>>, ProblemHttpResult>> ListTodayPlayers(
        AdminStatisticsService statistics,
        CancellationToken cancellationToken,
        int? page = null,
        int? pageSize = null,
        string? sort = null,
        bool? desc = null,
        string? search = null,
        bool? solved = null)
    {
        var result = await statistics.GetTodayPlayersAsync(
            new TodayPlayersFilter(search, solved), PageRequest.Create(page, pageSize, sort, desc), cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error.ToProblem();
    }

    private static async Task<Ok<AdminOverview>> GetAdminOverview(
        AdminStatisticsService statistics, CancellationToken cancellationToken) =>
        TypedResults.Ok(await statistics.GetOverviewAsync(cancellationToken));

    private static async Task<Ok<PlayerStats>> GetMine(
        HttpContext http, StatisticsService statistics, CancellationToken cancellationToken) =>
        TypedResults.Ok(await statistics.GetPlayerStatsAsync(http.GetOrCreatePlayerId(), cancellationToken));

    private static async Task<Results<Ok<Comparison>, ProblemHttpResult>> Compare(
        string? period, HttpContext http, StatisticsService statistics, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<ComparisonPeriod>(period ?? nameof(ComparisonPeriod.Today), ignoreCase: true, out var parsed)
            || !Enum.IsDefined(parsed))
        {
            return InvalidPeriod.ToProblem();
        }

        return TypedResults.Ok(await statistics.CompareAsync(http.GetOrCreatePlayerId(), parsed, cancellationToken));
    }
}
