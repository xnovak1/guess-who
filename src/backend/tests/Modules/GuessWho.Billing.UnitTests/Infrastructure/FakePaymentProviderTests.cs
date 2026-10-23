using GuessWho.Billing.Application;
using GuessWho.Billing.Domain;
using GuessWho.Billing.Infrastructure.Providers;

namespace GuessWho.Billing.UnitTests.Infrastructure;

public class FakePaymentProviderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static CheckoutRequest Request(string key) => new(
        Guid.NewGuid(), 300, "eur", "Donation", key, new Uri("https://app.example/thanks"), new Uri("https://app.example/support"));

    [Fact]
    public async Task Checkout_GoesStraightToTheSuccessPage_AndIsPaid()
    {
        var provider = new FakePaymentProvider();

        var checkout = (await provider.CreateCheckoutAsync(Request("k1"), Ct)).Value;

        checkout.Url.ShouldBe(new Uri("https://app.example/thanks"));
        (await provider.GetOutcomeAsync(checkout.Id, Ct)).Value.ShouldBe(PaymentOutcome.Paid);
    }

    [Fact]
    public async Task Checkout_IsIdempotentOnTheKey()
    {
        var provider = new FakePaymentProvider();

        var first = (await provider.CreateCheckoutAsync(Request("k1"), Ct)).Value;
        var again = (await provider.CreateCheckoutAsync(Request("k1"), Ct)).Value;
        var other = (await provider.CreateCheckoutAsync(Request("k2"), Ct)).Value;

        again.Id.ShouldBe(first.Id);
        other.Id.ShouldNotBe(first.Id);
    }

    [Fact]
    public void Webhooks_AreNeverAccepted() =>
        new FakePaymentProvider().ReadNotification("{}", new Dictionary<string, string>()).Error
            .ShouldBe(BillingErrors.InvalidNotification);
}
