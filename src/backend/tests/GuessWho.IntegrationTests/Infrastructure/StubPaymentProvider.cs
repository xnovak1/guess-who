using System.Collections.Concurrent;
using System.Text.Json;
using GuessWho.Billing.Application;
using GuessWho.Billing.Domain;
using GuessWho.SharedKernel;

namespace GuessWho.IntegrationTests.Infrastructure;

/// <summary>
/// Payment provider that, like Stripe, returns the same checkout for a repeated idempotency key. Its webhook
/// takes <c>{"checkoutId": "...", "outcome": "Paid"}</c> and counts as verified with the <see cref="SignatureHeader"/>.
/// </summary>
public sealed class StubPaymentProvider : IPaymentProvider
{
    public const string SignatureHeader = "X-Stub-Signature";
    public const string ValidSignature = "trusted";

    private readonly ConcurrentDictionary<string, CheckoutSession> _byKey = new();
    private readonly ConcurrentDictionary<string, int> _calls = new();

    public string Name => "stub";

    /// <summary>What <see cref="GetOutcomeAsync"/> reports, per checkout id; pending otherwise.</summary>
    public ConcurrentDictionary<string, PaymentOutcome> Outcomes { get; } = new();

    public ConcurrentQueue<CheckoutRequest> Requests { get; } = new();

    /// <summary>How many times a checkout was requested with the idempotency key.</summary>
    public int CallsFor(string idempotencyKey) => _calls.GetValueOrDefault(idempotencyKey);

    public Task<Result<CheckoutSession>> CreateCheckoutAsync(CheckoutRequest request, CancellationToken cancellationToken)
    {
        Requests.Enqueue(request);
        _calls.AddOrUpdate(request.IdempotencyKey, 1, (_, count) => count + 1);
        var session = _byKey.GetOrAdd(request.IdempotencyKey, _ =>
        {
            var id = "cs_stub_" + Guid.NewGuid().ToString("N");
            return new CheckoutSession(id, new Uri($"https://checkout.stub.example/{id}"));
        });
        return Task.FromResult<Result<CheckoutSession>>(session);
    }

    public Task<Result<PaymentOutcome>> GetOutcomeAsync(string checkoutId, CancellationToken cancellationToken) =>
        Task.FromResult<Result<PaymentOutcome>>(Outcomes.GetValueOrDefault(checkoutId, PaymentOutcome.Pending));

    public Result<PaymentNotification?> ReadNotification(string payload, IReadOnlyDictionary<string, string> headers)
    {
        if (headers.GetValueOrDefault(SignatureHeader) != ValidSignature)
        {
            return BillingErrors.InvalidNotification;
        }

        var body = JsonSerializer.Deserialize<StubEvent>(payload, JsonSerializerOptions.Web)!;
        return new PaymentNotification(body.CheckoutId, Enum.Parse<PaymentOutcome>(body.Outcome));
    }

    private sealed record StubEvent(string CheckoutId, string Outcome);
}
