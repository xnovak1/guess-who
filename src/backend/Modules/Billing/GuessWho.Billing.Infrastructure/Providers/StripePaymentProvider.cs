using GuessWho.Billing.Application;
using GuessWho.Billing.Domain;
using GuessWho.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Stripe;
using Stripe.Checkout;

namespace GuessWho.Billing.Infrastructure.Providers;

/// <summary>
/// Stripe Checkout: Stripe hosts the payment page, so card details never reach this app. Outcomes arrive by
/// webhook (<c>checkout.session.*</c> events, verified with the endpoint's signing secret) and can also be
/// looked up on demand.
/// </summary>
internal sealed partial class StripePaymentProvider(
    IStripeClient client,
    IOptions<BillingOptions> options,
    ILogger<StripePaymentProvider> logger) : IPaymentProvider
{
    public const string SignatureHeader = "Stripe-Signature";

    /// <summary>Metadata key under which our donation id is stored with the checkout.</summary>
    public const string DonationIdKey = "donation_id";

    public string Name => "stripe";

    public async Task<Result<CheckoutSession>> CreateCheckoutAsync(CheckoutRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var metadata = new Dictionary<string, string> { [DonationIdKey] = request.DonationId.ToString() };
        var create = new SessionCreateOptions
        {
            Mode = "payment",
            SubmitType = "donate",
            ClientReferenceId = request.DonationId.ToString(),
            LineItems =
            [
                new SessionLineItemOptions
                {
                    Quantity = 1,
                    PriceData = new SessionLineItemPriceDataOptions
                    {
                        Currency = request.Currency,
                        UnitAmount = request.AmountMinor,
                        ProductData = new SessionLineItemPriceDataProductDataOptions { Name = request.Description },
                    },
                },
            ],
            Metadata = metadata,
            PaymentIntentData = new SessionPaymentIntentDataOptions { Metadata = metadata },
            SuccessUrl = request.SuccessUrl.ToString(),
            CancelUrl = request.CancelUrl.ToString(),
        };

        try
        {
            // Stripe returns the session it already created for this key instead of creating another one.
            var session = await new SessionService(client).CreateAsync(
                create, new RequestOptions { IdempotencyKey = request.IdempotencyKey }, cancellationToken);
            return new CheckoutSession(session.Id, new Uri(session.Url));
        }
        catch (Exception exception) when (exception is StripeException or HttpRequestException)
        {
            LogRequestFailed(exception, "create a checkout session");
            return BillingErrors.ProviderUnavailable;
        }
    }

    public async Task<Result<PaymentOutcome>> GetOutcomeAsync(string checkoutId, CancellationToken cancellationToken)
    {
        try
        {
            var session = await new SessionService(client).GetAsync(checkoutId, cancellationToken: cancellationToken);
            return OutcomeOf(session);
        }
        catch (Exception exception) when (exception is StripeException or HttpRequestException)
        {
            LogRequestFailed(exception, "read a checkout session");
            return BillingErrors.ProviderUnavailable;
        }
    }

    public Result<PaymentNotification?> ReadNotification(string payload, IReadOnlyDictionary<string, string> headers)
    {
        ArgumentNullException.ThrowIfNull(headers);

        if (options.Value.Stripe.WebhookSecret is not { } secret)
        {
            LogNoWebhookSecret();
            return BillingErrors.InvalidNotification;
        }

        if (!headers.TryGetValue(SignatureHeader, out var signature))
        {
            return BillingErrors.InvalidNotification;
        }

        Event stripeEvent;
        try
        {
            // The account's API version may differ from the SDK's; the checkout session fields read here are stable.
            stripeEvent = EventUtility.ConstructEvent(payload, signature, secret, throwOnApiVersionMismatch: false);
        }
        catch (StripeException exception)
        {
            LogInvalidSignature(exception.Message);
            return BillingErrors.InvalidNotification;
        }

        if (stripeEvent.Data?.Object is not Session session)
        {
            return Result.Success<PaymentNotification?>(null);
        }

        PaymentOutcome? outcome = stripeEvent.Type switch
        {
            // Card payments are paid on completion; delayed methods (bank debits) follow up with one of the async events.
            EventTypes.CheckoutSessionCompleted => OutcomeOf(session),
            EventTypes.CheckoutSessionAsyncPaymentSucceeded => PaymentOutcome.Paid,
            EventTypes.CheckoutSessionAsyncPaymentFailed => PaymentOutcome.Failed,
            EventTypes.CheckoutSessionExpired => PaymentOutcome.Expired,
            _ => null,
        };

        return Result.Success(outcome is { } known ? new PaymentNotification(session.Id, known) : null);
    }

    internal static PaymentOutcome OutcomeOf(Session session) =>
        session.Status == "expired"
            ? PaymentOutcome.Expired
            : session.PaymentStatus is "paid" or "no_payment_required"
                ? PaymentOutcome.Paid
                : PaymentOutcome.Pending;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Stripe request failed: could not {Operation}")]
    private partial void LogRequestFailed(Exception exception, string operation);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected a Stripe webhook: Billing:Stripe:WebhookSecret is not configured")]
    private partial void LogNoWebhookSecret();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected a Stripe webhook with an invalid signature: {Reason}")]
    private partial void LogInvalidSignature(string reason);
}
