using System.Diagnostics;
using GuessWho.IntegrationTests.Infrastructure;
using GuessWho.SharedKernel.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace GuessWho.IntegrationTests;

/// <summary>What the backend sends to the telemetry pipeline (Grafana in production, the Aspire dashboard locally).</summary>
[Collection(ApiTestGroup.Name)]
public class TelemetryTests(ApiFactory factory)
{
    private const string DatabaseBackedUrl = "/api/catalog/admin/dashboard/persons";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DatabaseCalls_AreTracedAndMeasured()
    {
        var spans = new List<Activity>();
        var metrics = new List<Metric>();
        await using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services
            .ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddInMemoryExporter(spans))
            .ConfigureOpenTelemetryMeterProvider(meters => meters.AddInMemoryExporter(metrics))));
        using var admin = ApiFactory.CreateClientFor(app, Roles.Admin);

        (await admin.GetAsync(new Uri(DatabaseBackedUrl, UriKind.Relative), Ct)).EnsureSuccessStatusCode();
        app.Services.GetRequiredService<TracerProvider>().ForceFlush();
        app.Services.GetRequiredService<MeterProvider>().ForceFlush();

        lock (spans)
        {
            spans.ShouldContain(span => span.Source.Name == "Npgsql");
        }

        metrics.ShouldContain(metric => metric.MeterName == "Npgsql");
    }

    [Fact]
    public void Resource_NamesTheService_WhenNoServiceNameIsConfigured()
    {
        var resource = factory.Services.GetRequiredService<TracerProvider>().GetResource();

        resource.Attributes.ShouldContain(attribute =>
            attribute.Key == "service.name" && Equals(attribute.Value, "guesswho-backend"));
    }
}
