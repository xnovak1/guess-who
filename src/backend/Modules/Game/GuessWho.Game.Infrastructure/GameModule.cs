using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GuessWho.Game.Infrastructure;

/// <summary>Composition entry point of the Game module.</summary>
public static class GameModule
{
    /// <summary>Database schema owned by this module.</summary>
    public const string Schema = "game";

    public static IServiceCollection AddGameModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        return services;
    }

    public static IEndpointRouteBuilder MapGameEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/api/game").WithTags("Game");

        return endpoints;
    }
}
