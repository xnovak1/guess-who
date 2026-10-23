using GuessWho.Billing.Infrastructure.Providers;

namespace GuessWho.Billing.UnitTests.Infrastructure;

public class BillingOptionsTests
{
    private static IEnumerable<string> Failures(BillingOptions options) =>
        new ValidateBillingOptions().Validate(null, options).Failures ?? [];

    private static BillingOptions Stripe(string? key, string? webhookSecret = null) => new()
    {
        Provider = PaymentProviderKind.Stripe,
        Stripe = new StripeOptions { SecretKey = key, WebhookSecret = webhookSecret },
    };

    [Fact]
    public void Defaults_TurnDonationsOff()
    {
        var options = new BillingOptions();

        options.Provider.ShouldBe(PaymentProviderKind.None);
        Failures(options).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("sk_test_abc", null)]
    [InlineData("rk_test_abc", "whsec_abc")]
    public void Stripe_AcceptsTestModeKeys(string key, string? webhookSecret) =>
        Failures(Stripe(key, webhookSecret)).ShouldBeEmpty();

    [Theory]
    [InlineData("sk_live_abc")]
    [InlineData("rk_live_abc")]
    [InlineData("pk_test_abc")]
    public void Stripe_RefusesLiveAndPublishableKeys(string key) =>
        Failures(Stripe(key)).ShouldHaveSingleItem().ShouldContain("test-mode key");

    [Fact]
    public void Stripe_RequiresAKey_AndBlankCountsAsMissing() =>
        Failures(Stripe("  ")).ShouldHaveSingleItem().ShouldContain("SecretKey is required");

    [Fact]
    public void Stripe_WebhookSecret_MustBeASigningSecret() =>
        Failures(Stripe("sk_test_abc", "sk_test_abc")).ShouldHaveSingleItem().ShouldContain("WebhookSecret");

    [Fact]
    public void PublicUrl_MustBeAbsolute() =>
        Failures(new BillingOptions { PublicUrl = "guesswho.example" }).ShouldHaveSingleItem().ShouldContain("PublicUrl");
}
