using GuessWho.Billing.Domain;
using GuessWho.SharedKernel;

namespace GuessWho.Billing.Application;

/// <summary>Stands in when no payment provider is configured: donations are switched off.</summary>
public sealed class DisabledPaymentProvider : IPaymentProvider
{
    public string Name => "disabled";

    public Task<Result<CheckoutSession>> CreateCheckoutAsync(CheckoutRequest request, CancellationToken cancellationToken) =>
        Task.FromResult<Result<CheckoutSession>>(BillingErrors.Disabled);

    public Task<Result<PaymentOutcome>> GetOutcomeAsync(string checkoutId, CancellationToken cancellationToken) =>
        Task.FromResult<Result<PaymentOutcome>>(BillingErrors.Disabled);

    public Result<PaymentNotification?> ReadNotification(string payload, IReadOnlyDictionary<string, string> headers) =>
        BillingErrors.Disabled;
}
