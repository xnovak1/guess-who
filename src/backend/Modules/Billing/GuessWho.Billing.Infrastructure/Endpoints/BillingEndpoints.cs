using GuessWho.Billing.Application;
using GuessWho.Billing.Domain;
using GuessWho.Billing.Infrastructure.Providers;
using GuessWho.SharedKernel.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace GuessWho.Billing.Infrastructure.Endpoints;

/// <summary>One-time donations through a hosted checkout, for anonymous and signed-in players alike.</summary>
internal static class BillingEndpoints
{
    /// <summary>Header carrying the browser's key of one donation attempt (a UUID).</summary>
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    /// <summary>Largest webhook body accepted; Stripe events are a few kilobytes.</summary>
    private const int MaxWebhookBytes = 256 * 1024;

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var billing = endpoints.MapGroup("/api/billing")
            .WithTags("Billing")
            .AddEndpointFilter(async (context, next) =>
            {
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(context);
            });

        billing.MapGet("/options", GetOptions);
        billing.MapPost("/donations", Start)
            .RequireRateLimiting(RateLimitPolicies.Donations)
            .WithDescription($"Starts a donation. Send a UUID in the {IdempotencyKeyHeader} header, the same for every retry of one attempt.");
        billing.MapGet("/donations/{id:guid}", Get);

        // Called by the payment provider, which cannot send our antiforgery token; its signature proves the origin.
        billing.MapPost("/webhooks/{provider}", ReceiveWebhook)
            .DisableAntiforgery()
            .ExcludeFromDescription();
    }

    private static Ok<DonationOptions> GetOptions(HttpContext http, DonationService donations)
    {
        // The donate page loads this first. Settling who the player is here means that concurrent clicks of a
        // first-time visitor arrive as one player, so the idempotency key can match them up.
        http.GetOrCreatePlayerId();
        return TypedResults.Ok(donations.GetOptions());
    }

    private static async Task<Results<Ok<StartedDonation>, ProblemHttpResult>> Start(
        StartDonationRequest request,
        HttpContext http,
        DonationService donations,
        IOptions<BillingOptions> options,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(http.Request.Headers[IdempotencyKeyHeader], out var idempotencyKey))
        {
            return BillingErrors.IdempotencyKeyMissing.ToProblem();
        }

        var userId = http.User.Identity?.IsAuthenticated == true ? http.GetPlayerId() : null;
        var started = await donations.StartAsync(
            new StartDonation(http.GetOrCreatePlayerId(), userId, request.AmountMinor, idempotencyKey, AppUrl(http, options.Value)),
            cancellationToken);
        return started.IsSuccess ? TypedResults.Ok(started.Value) : started.Error.ToProblem();
    }

    private static async Task<Results<Ok<DonationView>, ProblemHttpResult>> Get(
        Guid id, HttpContext http, DonationService donations, CancellationToken cancellationToken)
    {
        if (http.GetPlayerId() is not { } playerId)
        {
            return BillingErrors.NotFound.ToProblem();
        }

        var donation = await donations.GetAsync(playerId, id, cancellationToken);
        return donation.IsSuccess ? TypedResults.Ok(donation.Value) : donation.Error.ToProblem();
    }

    private static async Task<Results<Ok, ProblemHttpResult>> ReceiveWebhook(
        string provider, HttpContext http, DonationService donations, CancellationToken cancellationToken)
    {
        if (http.Request.ContentLength > MaxWebhookBytes)
        {
            return BillingErrors.InvalidNotification.ToProblem();
        }

        // Signatures are computed over the exact bytes sent, so read the body as it is.
        using var reader = new StreamReader(http.Request.Body);
        var payload = await reader.ReadToEndAsync(cancellationToken);
        var headers = http.Request.Headers.ToDictionary(h => h.Key, h => h.Value.ToString(), StringComparer.OrdinalIgnoreCase);

        var handled = await donations.HandleNotificationAsync(provider, payload, headers, cancellationToken);
        return handled.IsSuccess ? TypedResults.Ok() : handled.ToProblem();
    }

    /// <summary>
    /// Where the payment page sends the donor back to: the configured public URL, else the page's origin as the
    /// browser reports it (correct behind proxies), else this request's own host.
    /// </summary>
    internal static Uri AppUrl(HttpContext http, BillingOptions options)
    {
        var candidate = options.PublicUrl ?? http.Request.Headers.Origin.ToString();
        if (!(Uri.TryCreate(candidate, UriKind.Absolute, out var url)
              && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps)))
        {
            url = new Uri($"{http.Request.Scheme}://{http.Request.Host}{http.Request.PathBase}");
        }

        return url.AbsoluteUri.EndsWith('/') ? url : new Uri(url.AbsoluteUri + "/");
    }

    /// <param name="AmountMinor">Amount in euro cents.</param>
    internal sealed record StartDonationRequest(int? AmountMinor);
}
