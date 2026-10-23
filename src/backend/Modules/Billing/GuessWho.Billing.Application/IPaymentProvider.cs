using GuessWho.Billing.Domain;
using GuessWho.SharedKernel;

namespace GuessWho.Billing.Application;

/// <summary>
/// A payment service that runs a hosted checkout (Stripe Checkout, PayPal, a fake one for development…).
/// The rest of the module knows nothing about any concrete provider, so swapping one is configuration only.
/// </summary>
public interface IPaymentProvider
{
    /// <summary>Stable name, stored with each donation and used in the provider's webhook URL.</summary>
    string Name { get; }

    /// <summary>
    /// Creates a checkout the donor is sent to. Must be idempotent on <see cref="CheckoutRequest.IdempotencyKey"/>:
    /// repeating the call with the same key returns the same checkout instead of creating a second one.
    /// </summary>
    Task<Result<CheckoutSession>> CreateCheckoutAsync(CheckoutRequest request, CancellationToken cancellationToken);

    /// <summary>Asks the provider what has happened to a checkout so far.</summary>
    Task<Result<PaymentOutcome>> GetOutcomeAsync(string checkoutId, CancellationToken cancellationToken);

    /// <summary>
    /// Verifies and reads a webhook call from the provider. Returns <c>null</c> for authentic notifications
    /// that do not concern a checkout's outcome, and a failure when the call cannot be verified.
    /// </summary>
    Result<PaymentNotification?> ReadNotification(string payload, IReadOnlyDictionary<string, string> headers);
}

/// <param name="DonationId">Our id, stored with the provider's checkout so its notifications can be matched.</param>
/// <param name="IdempotencyKey">Passed to the provider so that retried calls cannot create a second charge.</param>
/// <param name="SuccessUrl">Where the donor returns after paying.</param>
/// <param name="CancelUrl">Where the donor returns when they cancel.</param>
public sealed record CheckoutRequest(
    Guid DonationId,
    int AmountMinor,
    string Currency,
    string Description,
    string IdempotencyKey,
    Uri SuccessUrl,
    Uri CancelUrl);

/// <param name="Id">The provider's id of the checkout.</param>
/// <param name="Url">The page the donor pays on.</param>
public sealed record CheckoutSession(string Id, Uri Url);

/// <param name="CheckoutId">The provider's id of the checkout the notification is about.</param>
public sealed record PaymentNotification(string CheckoutId, PaymentOutcome Outcome);
