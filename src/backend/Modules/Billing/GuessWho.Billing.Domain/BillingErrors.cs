using GuessWho.SharedKernel;

namespace GuessWho.Billing.Domain;

public static class BillingErrors
{
    public static readonly Error AmountOutOfRange = Error.Validation(
        "billing.amount_out_of_range",
        $"Donations can be from {DonationAmount.MinMinor / 100} € to {DonationAmount.MaxMinor / 100} €.");

    public static readonly Error IdempotencyKeyMissing = Error.Validation(
        "billing.idempotency_key_missing", "The request needs an Idempotency-Key header with a UUID.");

    public static readonly Error IdempotencyKeyReused = Error.Conflict(
        "billing.idempotency_key_reused", "This donation was already started with a different amount.");

    public static readonly Error DonationClosed = Error.Conflict(
        "billing.donation_closed", "This payment attempt has ended. Start a new donation to try again.");

    public static readonly Error CheckoutMismatch = Error.Conflict(
        "billing.checkout_mismatch", "The donation already has a different checkout.");

    public static readonly Error ConcurrentRequest = Error.Conflict(
        "billing.concurrent_request", "This donation was being started at the same time; please try again.");

    public static readonly Error NotFound = Error.NotFound("billing.not_found", "There is no such donation.");

    public static readonly Error Disabled = Error.Unavailable(
        "billing.disabled", "Donations are not available at the moment.");

    public static readonly Error ProviderUnavailable = Error.Unavailable(
        "billing.provider_unavailable", "The payment provider could not be reached. Please try again in a moment.");

    public static readonly Error InvalidNotification = Error.Validation(
        "billing.invalid_notification", "The payment notification could not be verified.");
}
