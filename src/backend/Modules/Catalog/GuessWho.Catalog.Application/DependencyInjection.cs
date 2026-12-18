using GuessWho.Catalog.Application.Caching;
using GuessWho.Catalog.Application.Dashboard;
using GuessWho.Catalog.Application.Imports;
using GuessWho.Catalog.Application.Persons;
using GuessWho.Catalog.Application.Puzzles;
using GuessWho.Catalog.Application.Recommendations;
using GuessWho.Catalog.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace GuessWho.Catalog.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddCatalogApplication(this IServiceCollection services)
    {
        services.AddSingleton<CatalogCache>();
        services.AddScoped<PersonKnowledgeImporter>();
        services.AddScoped<PersonImportScheduler>();
        services.AddSingleton<ImportJobProcessor>();
        services.AddSingleton<ImportJobNotifier>();
        services.AddScoped<PersonCommands>();
        services.AddScoped<PersonQueries>();
        services.AddScoped<PersonRecommendations>();
        services.AddScoped<DailyPuzzleService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<ICatalogApi, CatalogApi>();

        return services;
    }
}
