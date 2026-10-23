using GuessWho.Billing.Application;
using GuessWho.Billing.Domain;
using GuessWho.SharedKernel;

namespace GuessWho.Billing.UnitTests.Application;

/// <summary>A provider that, like Stripe, returns the same checkout for a repeated idempotency key.</summary>
internal sealed class RecordingPaymentProvider : IPaymentProvider
{
    private readonly Dictionary<string, CheckoutSession> _byKey = [];

    public string Name => "test";

    public List<CheckoutRequest> Requests { get; } = [];

    public Dictionary<string, PaymentOutcome> Outcomes { get; } = [];

    public Error? FailWith { get; set; }

    public PaymentNotification? NextNotification { get; set; }

    public Task<Result<CheckoutSession>> CreateCheckoutAsync(CheckoutRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (FailWith is { } error)
        {
            return Task.FromResult<Result<CheckoutSession>>(error);
        }

        if (!_byKey.TryGetValue(request.IdempotencyKey, out var session))
        {
            var id = $"cs_{_byKey.Count + 1}";
            session = new CheckoutSession(id, new Uri($"https://pay.example/{id}"));
            _byKey[request.IdempotencyKey] = session;
        }

        return Task.FromResult<Result<CheckoutSession>>(session);
    }

    public Task<Result<PaymentOutcome>> GetOutcomeAsync(string checkoutId, CancellationToken cancellationToken) =>
        Task.FromResult<Result<PaymentOutcome>>(Outcomes.GetValueOrDefault(checkoutId, PaymentOutcome.Pending));

    public Result<PaymentNotification?> ReadNotification(string payload, IReadOnlyDictionary<string, string> headers) =>
        payload == "valid" ? Result.Success(NextNotification) : BillingErrors.InvalidNotification;
}
