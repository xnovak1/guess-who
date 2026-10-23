using GuessWho.SharedKernel;

namespace GuessWho.Billing.Domain;

public enum DonationStatus
{
    /// <summary>Created; the donor has not finished paying (or the provider has not told us yet).</summary>
    Pending,
    Paid,

    /// <summary>The payment was attempted and declined (e.g. a delayed bank payment that failed).</summary>
    Failed,

    /// <summary>The donor left the checkout without paying and it timed out.</summary>
    Expired,
}

/// <summary>
/// A one-time donation. It is created before the donor is sent to the payment provider and is settled when
/// the provider reports the outcome. The donor's idempotency key makes repeated "Donate" clicks one donation.
/// </summary>
public sealed class Donation : Entity<Guid>
{
    private Donation(
        Guid id, Guid playerId, Guid? userId, DonationAmount amount, Guid idempotencyKey, string provider, DateTimeOffset createdAt)
        : base(id)
    {
        PlayerId = playerId;
        UserId = userId;
        AmountMinor = amount.Minor;
        Currency = DonationAmount.Currency;
        IdempotencyKey = idempotencyKey;
        Provider = provider;
        Status = DonationStatus.Pending;
        CreatedAt = createdAt;
    }

    // Used by EF Core.
    private Donation()
        : base(Guid.Empty)
    {
    }

    /// <summary>Who donated: the user id when signed in, otherwise the anonymous player id.</summary>
    public Guid PlayerId { get; private set; }

    /// <summary>The donor's account; <c>null</c> for anonymous donations, which earn no supporter badge.</summary>
    public Guid? UserId { get; private set; }

    /// <summary>Amount in the currency's minor unit (cents).</summary>
    public int AmountMinor { get; private set; }

    /// <summary>ISO 4217 code, lower case as payment providers use it.</summary>
    public string Currency { get; private set; } = DonationAmount.Currency;

    /// <summary>Chosen by the donor's browser once per donation attempt; unique per player.</summary>
    public Guid IdempotencyKey { get; private set; }

    /// <summary>Name of the payment provider that handles the checkout.</summary>
    public string Provider { get; private set; } = string.Empty;

    /// <summary>The provider's id of the checkout, once it has been created.</summary>
    public string? CheckoutId { get; private set; }

    /// <summary>Where the donor pays; only meaningful while the donation is pending.</summary>
    public string? CheckoutUrl { get; private set; }

    public DonationStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? PaidAt { get; private set; }

    public static Donation Start(
        Guid playerId, Guid? userId, DonationAmount amount, Guid idempotencyKey, string provider, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(amount);
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        if (playerId == Guid.Empty)
        {
            throw new ArgumentException("A player id is required.", nameof(playerId));
        }

        if (idempotencyKey == Guid.Empty)
        {
            throw new ArgumentException("An idempotency key is required.", nameof(idempotencyKey));
        }

        return new Donation(Guid.CreateVersion7(), playerId, userId, amount, idempotencyKey, provider, now);
    }

    /// <summary>
    /// Whether a repeated request with the same idempotency key asks for the same donation. A different
    /// amount under the same key is a client bug, not a second donation.
    /// </summary>
    public bool Matches(DonationAmount amount)
    {
        ArgumentNullException.ThrowIfNull(amount);

        return AmountMinor == amount.Minor;
    }

    /// <summary>Records the provider's checkout. Repeating it with the same checkout is harmless.</summary>
    public Result AttachCheckout(string checkoutId, string checkoutUrl)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(checkoutId);
        ArgumentException.ThrowIfNullOrWhiteSpace(checkoutUrl);

        if (CheckoutId is not null && CheckoutId != checkoutId)
        {
            return Result.Failure(BillingErrors.CheckoutMismatch);
        }

        CheckoutId = checkoutId;
        CheckoutUrl = checkoutUrl;
        return Result.Success();
    }

    /// <summary>
    /// Applies an outcome reported by the provider. Providers may report the same outcome several times and
    /// out of order, so a paid donation stays paid and repeats change nothing.
    /// </summary>
    /// <returns>Whether the status changed.</returns>
    public bool Settle(PaymentOutcome outcome, DateTimeOffset at)
    {
        if (Status == DonationStatus.Paid)
        {
            return false;
        }

        var next = outcome switch
        {
            PaymentOutcome.Paid => DonationStatus.Paid,
            PaymentOutcome.Failed => DonationStatus.Failed,
            PaymentOutcome.Expired => DonationStatus.Expired,
            _ => Status,
        };

        // A failed or expired checkout can still turn out paid (a delayed payment); nothing else moves it.
        if (next == Status || (Status != DonationStatus.Pending && next != DonationStatus.Paid))
        {
            return false;
        }

        Status = next;
        PaidAt = next == DonationStatus.Paid ? at : null;
        CheckoutUrl = null;
        return true;
    }
}

/// <summary>What a payment provider says happened to a checkout.</summary>
public enum PaymentOutcome
{
    /// <summary>Nothing final yet.</summary>
    Pending,
    Paid,
    Failed,
    Expired,
}
