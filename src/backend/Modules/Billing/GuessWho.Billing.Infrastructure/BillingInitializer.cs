using GuessWho.Billing.Infrastructure.Persistence;
using GuessWho.Billing.Infrastructure.Providers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GuessWho.Billing.Infrastructure;

/// <summary>Applies the Billing migrations on startup and reports which payment provider takes donations.</summary>
internal sealed partial class BillingInitializer(
    IServiceProvider services,
    IConfiguration configuration,
    IOptions<BillingOptions> billing,
    ILogger<BillingInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (configuration.GetValue("Database:MigrateOnStartup", defaultValue: true))
        {
            await using var scope = services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<BillingDbContext>().Database.MigrateAsync(cancellationToken);
        }

        switch (billing.Value.Provider)
        {
            case PaymentProviderKind.None:
                LogDisabled();
                break;
            case PaymentProviderKind.Fake:
                LogFake();
                break;
            default:
                LogProvider(billing.Value.Provider, billing.Value.Stripe.WebhookSecret is not null);
                break;
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Donations are off (no Billing:Provider configured)")]
    private partial void LogDisabled();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Using the FAKE payment provider: every donation counts as paid at once. Configure Billing:Provider for real (test-mode) checkouts.")]
    private partial void LogFake();

    [LoggerMessage(Level = LogLevel.Information, Message = "Payment provider: {Provider} (test mode), webhooks {WebhooksConfigured}")]
    private partial void LogProvider(PaymentProviderKind provider, bool webhooksConfigured);
}
