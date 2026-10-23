using GuessWho.Billing.Domain;
using GuessWho.Billing.Infrastructure.Providers;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Stripe;

namespace GuessWho.Billing.UnitTests.Infrastructure;

/// <summary>Webhook verification and parsing; no request reaches Stripe.</summary>
public class StripePaymentProviderTests
{
    private const string Secret = "whsec_unit_test_secret";

    private static StripePaymentProvider Provider(string? webhookSecret = Secret) => new(
        Substitute.For<IStripeClient>(),
        Options.Create(new BillingOptions
        {
            Provider = PaymentProviderKind.Stripe,
            Stripe = new StripeOptions { SecretKey = "sk_test_unit", WebhookSecret = webhookSecret },
        }),
        NullLogger<StripePaymentProvider>.Instance);

    private static string Event(string type, string status = "complete", string paymentStatus = "paid") =>
        $$"""
        {
          "id": "evt_test_1",
          "object": "event",
          "api_version": "{{StripeConfiguration.ApiVersion}}",
          "created": 1761220800,
          "type": "{{type}}",
          "data": {
            "object": {
              "id": "cs_test_1",
              "object": "checkout.session",
              "status": "{{status}}",
              "payment_status": "{{paymentStatus}}",
              "metadata": { "donation_id": "0199f0a0-0000-7000-8000-000000000001" }
            }
          }
        }
        """;

    private static Dictionary<string, string> Signed(string payload, string secret = Secret) =>
        new() { [StripePaymentProvider.SignatureHeader] = EventUtility.GenerateSignatureHeader(payload, secret, null) };

    [Theory]
    [InlineData("checkout.session.completed", "complete", "paid", PaymentOutcome.Paid)]
    [InlineData("checkout.session.completed", "complete", "unpaid", PaymentOutcome.Pending)]
    [InlineData("checkout.session.async_payment_succeeded", "complete", "paid", PaymentOutcome.Paid)]
    [InlineData("checkout.session.async_payment_failed", "complete", "unpaid", PaymentOutcome.Failed)]
    [InlineData("checkout.session.expired", "expired", "unpaid", PaymentOutcome.Expired)]
    public void SignedCheckoutEvents_AreRead(string type, string status, string paymentStatus, PaymentOutcome expected)
    {
        var payload = Event(type, status, paymentStatus);

        var notification = Provider().ReadNotification(payload, Signed(payload));

        notification.IsSuccess.ShouldBeTrue();
        notification.Value.ShouldBe(new GuessWho.Billing.Application.PaymentNotification("cs_test_1", expected));
    }

    [Fact]
    public void OtherEvents_AreAcknowledged_ButIgnored()
    {
        var payload = Event("checkout.session.created");

        var notification = Provider().ReadNotification(payload, Signed(payload));

        notification.IsSuccess.ShouldBeTrue();
        notification.Value.ShouldBeNull();
    }

    [Fact]
    public void AWrongSignature_IsRejected()
    {
        var payload = Event("checkout.session.completed");

        Provider().ReadNotification(payload, Signed(payload, "whsec_someone_else")).Error
            .ShouldBe(BillingErrors.InvalidNotification);
    }

    [Fact]
    public void ATamperedPayload_IsRejected()
    {
        var signed = Signed(Event("checkout.session.completed", paymentStatus: "unpaid"));

        Provider().ReadNotification(Event("checkout.session.completed"), signed).Error
            .ShouldBe(BillingErrors.InvalidNotification);
    }

    [Fact]
    public void AMissingSignature_IsRejected() =>
        Provider().ReadNotification(Event("checkout.session.completed"), new Dictionary<string, string>()).Error
            .ShouldBe(BillingErrors.InvalidNotification);

    [Fact]
    public void WithoutAWebhookSecret_EverythingIsRejected()
    {
        var payload = Event("checkout.session.completed");

        Provider(webhookSecret: null).ReadNotification(payload, Signed(payload)).Error
            .ShouldBe(BillingErrors.InvalidNotification);
    }
}
