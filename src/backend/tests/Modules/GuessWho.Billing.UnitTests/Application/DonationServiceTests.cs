using GuessWho.Billing.Application;
using GuessWho.Billing.Domain;
using GuessWho.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace GuessWho.Billing.UnitTests.Application;

public class DonationServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 23, 12, 0, 0, TimeSpan.Zero);
    private static readonly Uri AppUrl = new("https://guesswho.example/");

    private readonly FakeBillingStore _store = new();
    private readonly RecordingPaymentProvider _provider = new();
    private readonly Guid _player = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private DonationService Service(IPaymentProvider? provider = null) => new(
        _store, _store, provider ?? _provider, new SystemClock(new FakeTimeProvider(Now)), NullLogger<DonationService>.Instance);

    private StartDonation Command(int? amountMinor = 300, Guid? key = null, Guid? userId = null) =>
        new(_player, userId, amountMinor, key ?? Guid.NewGuid(), AppUrl);

    [Fact]
    public void Options_OfferThePresetsAndRange()
    {
        var options = Service().GetOptions();

        options.Enabled.ShouldBeTrue();
        options.Provider.ShouldBe("test");
        options.Currency.ShouldBe("eur");
        options.PresetsMinor.ShouldBe([100, 300, 500]);
        (options.MinMinor, options.MaxMinor).ShouldBe((100, 10_000));
    }

    [Fact]
    public async Task Start_CreatesAPendingDonation_AndACheckout()
    {
        var started = await Service().StartAsync(Command(500, userId: _player), Ct);

        started.IsSuccess.ShouldBeTrue();
        started.Value.CheckoutUrl.ShouldBe(new Uri("https://pay.example/cs_1"));
        started.Value.Donation.Status.ShouldBe(DonationStatus.Pending);
        started.Value.Donation.AmountMinor.ShouldBe(500);
        started.Value.Donation.EarnsBadge.ShouldBeTrue();

        var donation = _store.Saved.ShouldHaveSingleItem();
        donation.CheckoutId.ShouldBe("cs_1");
        donation.Provider.ShouldBe("test");

        var request = _provider.Requests.ShouldHaveSingleItem();
        request.AmountMinor.ShouldBe(500);
        request.Currency.ShouldBe("eur");
        request.IdempotencyKey.ShouldBe($"donation-{donation.Id:N}");
        request.SuccessUrl.ShouldBe(new Uri($"https://guesswho.example/support/thanks?donation={donation.Id}"));
        request.CancelUrl.ShouldBe(new Uri("https://guesswho.example/support?cancelled=true"));
    }

    [Fact]
    public async Task Start_TwiceWithTheSameKey_IsOneDonation()
    {
        var key = Guid.NewGuid();

        var first = await Service().StartAsync(Command(key: key), Ct);
        var second = await Service().StartAsync(Command(key: key), Ct);

        _store.Saved.ShouldHaveSingleItem();
        _provider.Requests.ShouldHaveSingleItem();
        second.Value.Donation.Id.ShouldBe(first.Value.Donation.Id);
        second.Value.CheckoutUrl.ShouldBe(first.Value.CheckoutUrl);
    }

    [Fact]
    public async Task Start_WithANewKey_IsANewDonation()
    {
        await Service().StartAsync(Command(), Ct);
        await Service().StartAsync(Command(), Ct);

        _store.Saved.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Start_LosingAConcurrentInsert_ContinuesWithTheWinnersDonation()
    {
        var key = Guid.NewGuid();
        var winner = Donation.Start(_player, null, DonationAmount.Create(300).Value, key, "test", Now);
        _store.InsertedConcurrently = winner;

        var started = await Service().StartAsync(Command(key: key), Ct);

        started.Value.Donation.Id.ShouldBe(winner.Id);
        _store.Saved.ShouldHaveSingleItem().CheckoutId.ShouldBe("cs_1");
    }

    [Fact]
    public async Task Start_ReusingAKeyForAnotherAmount_IsRejected()
    {
        var key = Guid.NewGuid();
        await Service().StartAsync(Command(300, key), Ct);

        var second = await Service().StartAsync(Command(500, key), Ct);

        second.Error.ShouldBe(BillingErrors.IdempotencyKeyReused);
        _store.Saved.ShouldHaveSingleItem().AmountMinor.ShouldBe(300);
    }

    [Fact]
    public async Task Start_AgainAfterPaying_ReturnsThePaidDonation_WithoutACheckout()
    {
        var key = Guid.NewGuid();
        await Service().StartAsync(Command(key: key), Ct);
        _store.Saved[0].Settle(PaymentOutcome.Paid, Now);

        var again = await Service().StartAsync(Command(key: key), Ct);

        again.Value.CheckoutUrl.ShouldBeNull();
        again.Value.Donation.Status.ShouldBe(DonationStatus.Paid);
        _provider.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Start_AgainAfterExpiry_AsksForANewAttempt()
    {
        var key = Guid.NewGuid();
        await Service().StartAsync(Command(key: key), Ct);
        _store.Saved[0].Settle(PaymentOutcome.Expired, Now);

        var again = await Service().StartAsync(Command(key: key), Ct);

        again.Error.ShouldBe(BillingErrors.DonationClosed);
    }

    [Fact]
    public async Task Start_WhenTheProviderFails_KeepsThePendingDonation_AndARetrySucceeds()
    {
        var key = Guid.NewGuid();
        _provider.FailWith = BillingErrors.ProviderUnavailable;

        var failed = await Service().StartAsync(Command(key: key), Ct);
        _provider.FailWith = null;
        var retried = await Service().StartAsync(Command(key: key), Ct);

        failed.Error.ShouldBe(BillingErrors.ProviderUnavailable);
        retried.IsSuccess.ShouldBeTrue();
        _store.Saved.ShouldHaveSingleItem().CheckoutId.ShouldBe("cs_1");
        _provider.Requests.Select(r => r.IdempotencyKey).Distinct().ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(50)]
    [InlineData(20_000)]
    public async Task Start_RejectsAmountsOutOfRange(int? amountMinor)
    {
        var started = await Service().StartAsync(Command(amountMinor), Ct);

        started.Error.ShouldBe(BillingErrors.AmountOutOfRange);
        _store.Saved.ShouldBeEmpty();
    }

    [Fact]
    public async Task Start_RequiresAnIdempotencyKey()
    {
        var started = await Service().StartAsync(Command(key: Guid.Empty), Ct);

        started.Error.ShouldBe(BillingErrors.IdempotencyKeyMissing);
    }

    [Fact]
    public async Task Start_WhenDisabled_IsUnavailable()
    {
        var service = Service(new DisabledPaymentProvider());

        service.Enabled.ShouldBeFalse();
        (await service.StartAsync(Command(), Ct)).Error.ShouldBe(BillingErrors.Disabled);
    }

    [Fact]
    public async Task Get_AsksTheProviderWhilePending_AndSettles()
    {
        var started = await Service().StartAsync(Command(), Ct);
        _provider.Outcomes["cs_1"] = PaymentOutcome.Paid;

        var view = await Service().GetAsync(_player, started.Value.Donation.Id, Ct);

        view.Value.Status.ShouldBe(DonationStatus.Paid);
        view.Value.PaidAt.ShouldBe(Now);
        _store.Saved[0].Status.ShouldBe(DonationStatus.Paid);
    }

    [Fact]
    public async Task Get_SomeoneElsesDonation_IsNotFound()
    {
        var started = await Service().StartAsync(Command(), Ct);

        var view = await Service().GetAsync(Guid.NewGuid(), started.Value.Donation.Id, Ct);

        view.Error.ShouldBe(BillingErrors.NotFound);
    }

    [Fact]
    public async Task Notification_SettlesTheDonationOfTheCheckout()
    {
        await Service().StartAsync(Command(), Ct);
        _provider.NextNotification = new PaymentNotification("cs_1", PaymentOutcome.Paid);

        var handled = await Service().HandleNotificationAsync("test", "valid", new Dictionary<string, string>(), Ct);

        handled.IsSuccess.ShouldBeTrue();
        _store.Saved[0].Status.ShouldBe(DonationStatus.Paid);
    }

    [Fact]
    public async Task Notification_Repeated_IsHarmless()
    {
        await Service().StartAsync(Command(), Ct);
        _provider.NextNotification = new PaymentNotification("cs_1", PaymentOutcome.Paid);
        await Service().HandleNotificationAsync("test", "valid", new Dictionary<string, string>(), Ct);
        var saves = _store.SaveCount;

        var again = await Service().HandleNotificationAsync("test", "valid", new Dictionary<string, string>(), Ct);

        again.IsSuccess.ShouldBeTrue();
        _store.SaveCount.ShouldBe(saves);
    }

    [Fact]
    public async Task Notification_ThatCannotBeVerified_IsRejected()
    {
        var handled = await Service().HandleNotificationAsync("test", "forged", new Dictionary<string, string>(), Ct);

        handled.Error.ShouldBe(BillingErrors.InvalidNotification);
    }

    [Fact]
    public async Task Notification_ForAnotherProvider_IsNotFound()
    {
        var handled = await Service().HandleNotificationAsync("paypal", "valid", new Dictionary<string, string>(), Ct);

        handled.Error.ShouldBe(BillingErrors.NotFound);
    }

    [Fact]
    public async Task Notification_ForAnUnknownCheckout_IsAcknowledged()
    {
        _provider.NextNotification = new PaymentNotification("cs_elsewhere", PaymentOutcome.Paid);

        var handled = await Service().HandleNotificationAsync("test", "valid", new Dictionary<string, string>(), Ct);

        handled.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Supporters_AreUsersWithAPaidDonation()
    {
        var donor = Guid.NewGuid();
        var pending = Guid.NewGuid();
        var directory = new SupporterDirectory(_store);
        await Service().StartAsync(new StartDonation(donor, donor, 100, Guid.NewGuid(), AppUrl), Ct);
        await Service().StartAsync(new StartDonation(pending, pending, 100, Guid.NewGuid(), AppUrl), Ct);
        _store.Saved[0].Settle(PaymentOutcome.Paid, Now);

        (await directory.IsSupporterAsync(donor, Ct)).ShouldBeTrue();
        (await directory.IsSupporterAsync(pending, Ct)).ShouldBeFalse();
        (await directory.GetSupportersAsync([donor, pending], Ct)).ShouldBe([donor]);
    }
}
