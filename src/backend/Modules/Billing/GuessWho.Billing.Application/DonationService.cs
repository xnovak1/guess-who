using GuessWho.Billing.Domain;
using GuessWho.SharedKernel;
using Microsoft.Extensions.Logging;

namespace GuessWho.Billing.Application;

/// <summary>What the donate page offers.</summary>
/// <param name="Provider">Name of the payment provider, so the page can say who handles the payment.</param>
public sealed record DonationOptions(
    bool Enabled, string Provider, string Currency, IReadOnlyList<int> PresetsMinor, int MinMinor, int MaxMinor);

/// <param name="PlayerId">The donor: user id when signed in, otherwise the anonymous player id.</param>
/// <param name="UserId">The signed-in user, if any; only their donations earn the supporter badge.</param>
/// <param name="IdempotencyKey">Chosen by the browser once per donation attempt, so repeated clicks are one donation.</param>
/// <param name="AppUrl">Base URL of the app, which the provider sends the donor back to.</param>
public sealed record StartDonation(Guid PlayerId, Guid? UserId, int? AmountMinor, Guid IdempotencyKey, Uri AppUrl);

/// <param name="EarnsBadge">Whether the donation counts towards a supporter badge (it was made while signed in).</param>
public sealed record DonationView(
    Guid Id, int AmountMinor, string Currency, DonationStatus Status, bool EarnsBadge, DateTimeOffset CreatedAt, DateTimeOffset? PaidAt)
{
    public static DonationView From(Donation donation)
    {
        ArgumentNullException.ThrowIfNull(donation);

        return new DonationView(
            donation.Id,
            donation.AmountMinor,
            donation.Currency,
            donation.Status,
            donation.UserId is not null,
            donation.CreatedAt,
            donation.PaidAt);
    }
}

/// <param name="CheckoutUrl">Where to send the donor; <c>null</c> when the donation is already paid.</param>
public sealed record StartedDonation(DonationView Donation, Uri? CheckoutUrl);

public sealed partial class DonationService(
    IDonationRepository donations,
    IBillingUnitOfWork unitOfWork,
    IPaymentProvider provider,
    IClock clock,
    ILogger<DonationService> logger)
{
    public const string Description = "Donation to Guess Who";

    public bool Enabled => provider is not DisabledPaymentProvider;

    public DonationOptions GetOptions() => new(
        Enabled, provider.Name, DonationAmount.Currency, DonationAmount.PresetsMinor, DonationAmount.MinMinor, DonationAmount.MaxMinor);

    /// <summary>
    /// Starts a donation, or picks up the one already started with the same idempotency key: a double click,
    /// a retried request or the browser's back button never creates a second donation or a second charge.
    /// </summary>
    public async Task<Result<StartedDonation>> StartAsync(StartDonation command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!Enabled)
        {
            return BillingErrors.Disabled;
        }

        if (command.IdempotencyKey == Guid.Empty)
        {
            return BillingErrors.IdempotencyKeyMissing;
        }

        var amount = DonationAmount.Create(command.AmountMinor);
        if (amount.IsFailure)
        {
            return amount.Error;
        }

        var donation = await donations.GetByIdempotencyKeyAsync(command.PlayerId, command.IdempotencyKey, cancellationToken);
        if (donation is null)
        {
            donation = Donation.Start(
                command.PlayerId, command.UserId, amount.Value, command.IdempotencyKey, provider.Name, clock.UtcNow);
            donations.Add(donation);
            if (!await unitOfWork.TrySaveChangesAsync(cancellationToken))
            {
                // A concurrent request with the same key won the insert; continue with its donation.
                donation = await donations.GetByIdempotencyKeyAsync(command.PlayerId, command.IdempotencyKey, cancellationToken);
                if (donation is null)
                {
                    return BillingErrors.ConcurrentRequest;
                }
            }
        }

        if (!donation.Matches(amount.Value))
        {
            return BillingErrors.IdempotencyKeyReused;
        }

        switch (donation.Status)
        {
            case DonationStatus.Paid:
                return new StartedDonation(DonationView.From(donation), null);
            case DonationStatus.Failed or DonationStatus.Expired:
                return BillingErrors.DonationClosed;
        }

        if (donation.CheckoutUrl is not null)
        {
            return new StartedDonation(DonationView.From(donation), new Uri(donation.CheckoutUrl));
        }

        // The provider deduplicates on our key too, so concurrent requests for this donation get the same
        // checkout from it, and a crash between creating the checkout and saving it here is safe to retry.
        var checkout = await provider.CreateCheckoutAsync(
            new CheckoutRequest(
                donation.Id,
                donation.AmountMinor,
                donation.Currency,
                Description,
                $"donation-{donation.Id:N}",
                new Uri(command.AppUrl, $"support/thanks?donation={donation.Id}"),
                new Uri(command.AppUrl, "support?cancelled=true")),
            cancellationToken);
        if (checkout.IsFailure)
        {
            LogCheckoutFailed(donation.Id, checkout.Error.Code);
            return checkout.Error;
        }

        var attached = donation.AttachCheckout(checkout.Value.Id, checkout.Value.Url.ToString());
        if (attached.IsFailure)
        {
            return attached.Error;
        }

        await unitOfWork.TrySaveChangesAsync(cancellationToken);
        LogStarted(donation.Id, donation.AmountMinor, donation.Currency, provider.Name);
        return new StartedDonation(DonationView.From(donation), checkout.Value.Url);
    }

    /// <summary>
    /// One of the player's donations. While it is pending, asks the provider for news, so a donation is
    /// settled even when the provider's webhook has not arrived (or cannot reach this machine).
    /// </summary>
    public async Task<Result<DonationView>> GetAsync(Guid playerId, Guid donationId, CancellationToken cancellationToken)
    {
        var donation = await donations.GetAsync(donationId, cancellationToken);
        if (donation is null || donation.PlayerId != playerId)
        {
            return BillingErrors.NotFound;
        }

        if (donation.Status == DonationStatus.Pending && donation.CheckoutId is not null && donation.Provider == provider.Name)
        {
            var outcome = await provider.GetOutcomeAsync(donation.CheckoutId, cancellationToken);
            if (outcome.IsSuccess)
            {
                await SettleAsync(donation, outcome.Value, cancellationToken);
            }
        }

        return DonationView.From(donation);
    }

    /// <summary>Applies a webhook call from the payment provider named in its URL.</summary>
    public async Task<Result> HandleNotificationAsync(
        string providerName, string payload, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken)
    {
        if (!Enabled || !string.Equals(providerName, provider.Name, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure(BillingErrors.NotFound);
        }

        var notification = provider.ReadNotification(payload, headers);
        if (notification.IsFailure)
        {
            return Result.Failure(notification.Error);
        }

        if (notification.Value is not { } news)
        {
            return Result.Success();
        }

        var donation = await donations.GetByCheckoutAsync(provider.Name, news.CheckoutId, cancellationToken);
        if (donation is null)
        {
            // E.g. a checkout of another installation that shares the provider account; nothing to do here.
            LogUnknownCheckout(news.CheckoutId);
            return Result.Success();
        }

        await SettleAsync(donation, news.Outcome, cancellationToken);
        return Result.Success();
    }

    private async Task SettleAsync(Donation donation, PaymentOutcome outcome, CancellationToken cancellationToken)
    {
        if (donation.Settle(outcome, clock.UtcNow))
        {
            await unitOfWork.TrySaveChangesAsync(cancellationToken);
            LogSettled(donation.Id, donation.Status);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Donation {DonationId} started: {AmountMinor} {Currency} via {Provider}")]
    private partial void LogStarted(Guid donationId, int amountMinor, string currency, string provider);

    [LoggerMessage(Level = LogLevel.Information, Message = "Donation {DonationId} is now {Status}")]
    private partial void LogSettled(Guid donationId, DonationStatus status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Creating the checkout of donation {DonationId} failed: {ErrorCode}")]
    private partial void LogCheckoutFailed(Guid donationId, string errorCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "Ignored a payment notification for unknown checkout {CheckoutId}")]
    private partial void LogUnknownCheckout(string checkoutId);
}
