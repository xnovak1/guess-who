using GuessWho.SharedKernel;

namespace GuessWho.Billing.Domain;

/// <summary>A donation amount in euro cents, within the allowed range.</summary>
public sealed record DonationAmount
{
    public const string Currency = "eur";

    /// <summary>1 €.</summary>
    public const int MinMinor = 100;

    /// <summary>100 €.</summary>
    public const int MaxMinor = 10_000;

    /// <summary>The amounts offered as one-click choices: 1 €, 3 € and 5 €.</summary>
    public static readonly IReadOnlyList<int> PresetsMinor = [100, 300, 500];

    private DonationAmount(int minor)
    {
        Minor = minor;
    }

    public int Minor { get; }

    public static Result<DonationAmount> Create(int? minor) =>
        minor is { } value && value is >= MinMinor and <= MaxMinor
            ? new DonationAmount(value)
            : BillingErrors.AmountOutOfRange;
}
