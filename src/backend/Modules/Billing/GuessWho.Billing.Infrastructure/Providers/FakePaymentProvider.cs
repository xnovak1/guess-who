using GuessWho.Billing.Application;
using GuessWho.Billing.Domain;
using GuessWho.SharedKernel;

namespace GuessWho.Billing.Infrastructure.Providers;

/// <summary>
/// Pretends every checkout is paid at once: the donor goes straight to the thank-you page. For development and
/// tests without a payment account. Checkout ids are derived from the idempotency key, so it is idempotent too.
/// </summary>
internal sealed class FakePaymentProvider : IPaymentProvider
{
    private const string IdPrefix = "fake_";

    public string Name => "fake";

    public Task<Result<CheckoutSession>> CreateCheckoutAsync(CheckoutRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Task.FromResult<Result<CheckoutSession>>(new CheckoutSession(IdPrefix + request.IdempotencyKey, request.SuccessUrl));
    }

    public Task<Result<PaymentOutcome>> GetOutcomeAsync(string checkoutId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(checkoutId);

        return Task.FromResult<Result<PaymentOutcome>>(
            checkoutId.StartsWith(IdPrefix, StringComparison.Ordinal) ? PaymentOutcome.Paid : BillingErrors.NotFound);
    }

    // The fake provider never calls back; anything arriving at its webhook is not from it.
    public Result<PaymentNotification?> ReadNotification(string payload, IReadOnlyDictionary<string, string> headers) =>
        BillingErrors.InvalidNotification;
}
