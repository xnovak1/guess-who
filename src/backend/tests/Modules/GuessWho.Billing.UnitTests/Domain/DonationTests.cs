using GuessWho.Billing.Domain;

namespace GuessWho.Billing.UnitTests.Domain;

public class DonationTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 23, 12, 0, 0, TimeSpan.Zero);

    private static DonationAmount Euros(int euros) => DonationAmount.Create(euros * 100).Value;

    private static Donation NewDonation(Guid? userId = null) =>
        Donation.Start(Guid.NewGuid(), userId, Euros(3), Guid.NewGuid(), "fake", Now);

    [Theory]
    [InlineData(100)]
    [InlineData(250)]
    [InlineData(10_000)]
    public void Amount_AcceptsOneToOneHundredEuros(int minor) =>
        DonationAmount.Create(minor).Value.Minor.ShouldBe(minor);

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(99)]
    [InlineData(10_001)]
    [InlineData(-500)]
    public void Amount_RejectsAnythingElse(int? minor) =>
        DonationAmount.Create(minor).Error.ShouldBe(BillingErrors.AmountOutOfRange);

    [Fact]
    public void Presets_AreWithinTheRange() =>
        DonationAmount.PresetsMinor.ShouldAllBe(p => DonationAmount.Create(p).IsSuccess);

    [Fact]
    public void Start_CreatesPendingEuroDonation()
    {
        var player = Guid.NewGuid();
        var key = Guid.NewGuid();

        var donation = Donation.Start(player, player, Euros(5), key, "stripe", Now);

        donation.Id.ShouldNotBe(Guid.Empty);
        donation.PlayerId.ShouldBe(player);
        donation.UserId.ShouldBe(player);
        donation.AmountMinor.ShouldBe(500);
        donation.Currency.ShouldBe("eur");
        donation.IdempotencyKey.ShouldBe(key);
        donation.Status.ShouldBe(DonationStatus.Pending);
        donation.CheckoutId.ShouldBeNull();
        donation.PaidAt.ShouldBeNull();
    }

    [Fact]
    public void Start_RequiresAnIdempotencyKey() =>
        Should.Throw<ArgumentException>(() => Donation.Start(Guid.NewGuid(), null, Euros(1), Guid.Empty, "fake", Now));

    [Fact]
    public void Matches_ComparesTheAmount()
    {
        var donation = NewDonation();

        donation.Matches(Euros(3)).ShouldBeTrue();
        donation.Matches(Euros(5)).ShouldBeFalse();
    }

    [Fact]
    public void AttachCheckout_CanBeRepeated_ButNotChanged()
    {
        var donation = NewDonation();

        donation.AttachCheckout("cs_1", "https://pay.example/cs_1").IsSuccess.ShouldBeTrue();
        donation.AttachCheckout("cs_1", "https://pay.example/cs_1").IsSuccess.ShouldBeTrue();
        donation.AttachCheckout("cs_2", "https://pay.example/cs_2").Error.ShouldBe(BillingErrors.CheckoutMismatch);
        donation.CheckoutId.ShouldBe("cs_1");
    }

    [Fact]
    public void Settle_Paid_RecordsTheTime_AndDropsTheCheckoutUrl()
    {
        var donation = NewDonation();
        donation.AttachCheckout("cs_1", "https://pay.example/cs_1");

        donation.Settle(PaymentOutcome.Paid, Now).ShouldBeTrue();

        donation.Status.ShouldBe(DonationStatus.Paid);
        donation.PaidAt.ShouldBe(Now);
        donation.CheckoutUrl.ShouldBeNull();
    }

    [Fact]
    public void Settle_IsIdempotent_AndPaidStaysPaid()
    {
        var donation = NewDonation();
        donation.Settle(PaymentOutcome.Paid, Now);

        donation.Settle(PaymentOutcome.Paid, Now.AddMinutes(1)).ShouldBeFalse();
        donation.Settle(PaymentOutcome.Expired, Now.AddMinutes(2)).ShouldBeFalse();
        donation.Settle(PaymentOutcome.Failed, Now.AddMinutes(3)).ShouldBeFalse();

        donation.Status.ShouldBe(DonationStatus.Paid);
        donation.PaidAt.ShouldBe(Now);
    }

    [Fact]
    public void Settle_Pending_ChangesNothing()
    {
        var donation = NewDonation();

        donation.Settle(PaymentOutcome.Pending, Now).ShouldBeFalse();

        donation.Status.ShouldBe(DonationStatus.Pending);
    }

    [Fact]
    public void Settle_AfterExpiry_OnlyALatePaymentCounts()
    {
        var donation = NewDonation();
        donation.Settle(PaymentOutcome.Expired, Now).ShouldBeTrue();

        donation.Settle(PaymentOutcome.Failed, Now).ShouldBeFalse();
        donation.Status.ShouldBe(DonationStatus.Expired);

        donation.Settle(PaymentOutcome.Paid, Now.AddHours(1)).ShouldBeTrue();
        donation.Status.ShouldBe(DonationStatus.Paid);
    }
}
