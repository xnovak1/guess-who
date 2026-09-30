using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GuessWho.Statistics.Infrastructure;

/// <summary>Composition entry point of the Statistics module.</summary>
public static class StatisticsModule
{
    /// <summary>Database schema owned by this module.</summary>
    public const string Schema = "statistics";

    public static IServiceCollection AddStatisticsModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        return services;
    }

    public static IEndpointRouteBuilder MapStatisticsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/api/statistics").WithTags("Statistics");

        return endpoints;
    }
}
