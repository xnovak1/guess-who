using GuessWho.Billing.Application;
using GuessWho.Billing.Contracts;
using GuessWho.Billing.Infrastructure.Endpoints;
using GuessWho.Billing.Infrastructure.Persistence;
using GuessWho.Billing.Infrastructure.Providers;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stripe;

namespace GuessWho.Billing.Infrastructure;

/// <summary>Composition entry point of the Billing module: one-time donations through a payment provider.</summary>
public static class BillingModule
{
    /// <summary>Database schema owned by this module.</summary>
    public const string Schema = "billing";

    /// <summary>Name of the shared application database connection string.</summary>
    public const string ConnectionName = "guesswho";

    public static IServiceCollection AddBillingModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddDbContext<BillingDbContext>((provider, options) => ConfigureDbContext(
            options,
            provider.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionName)
                ?? throw new InvalidOperationException($"Connection string '{ConnectionName}' is not configured.")));
        services.AddScoped<IBillingUnitOfWork>(provider => provider.GetRequiredService<BillingDbContext>());
        services.AddScoped<IDonationRepository, DonationRepository>();
        services.AddHealthChecks().AddDbContextCheck<BillingDbContext>("billing-db");

        services.AddScoped<DonationService>();
        services.AddScoped<ISupporterDirectory, SupporterDirectory>();

        // Payment provider: configuration only. Invalid settings (e.g. a live Stripe key) stop the app at startup.
        services.AddOptions<BillingOptions>().BindConfiguration(BillingOptions.SectionName).ValidateOnStart();
        services.AddSingleton<IValidateOptions<BillingOptions>, ValidateBillingOptions>();
        services.AddHttpClient(nameof(StripePaymentProvider));
        services.AddSingleton<IStripeClient>(provider => new StripeClient(
            apiKey: provider.GetRequiredService<IOptions<BillingOptions>>().Value.Stripe.SecretKey,
            httpClient: new SystemNetHttpClient(
                provider.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(StripePaymentProvider)),
                // Safe to retry: every checkout is created with our idempotency key.
                maxNetworkRetries: 2)));
        services.AddSingleton<IPaymentProvider>(provider =>
            provider.GetRequiredService<IOptions<BillingOptions>>().Value.Provider switch
            {
                PaymentProviderKind.Fake => new FakePaymentProvider(),
                PaymentProviderKind.Stripe => ActivatorUtilities.CreateInstance<StripePaymentProvider>(provider),
                _ => new DisabledPaymentProvider(),
            });

        services.AddHostedService<BillingInitializer>();

        return services;
    }

    public static IEndpointRouteBuilder MapBillingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        BillingEndpoints.Map(endpoints);

        return endpoints;
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(BillingDbContext.MigrationsHistoryTable, Schema))
            .UseSnakeCaseNamingConvention();
}
