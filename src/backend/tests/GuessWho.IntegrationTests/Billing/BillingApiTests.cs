using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GuessWho.Billing.Domain;
using GuessWho.IntegrationTests.Infrastructure;

namespace GuessWho.IntegrationTests.Billing;

[Collection(ApiTestGroup.Name)]
public sealed class BillingApiTests(ApiFactory factory)
{
    private const string Password = "correct horse battery";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<HttpResponseMessage> DonateAsync(HttpClient client, int amountMinor, Guid? key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/billing/donations")
        {
            Content = JsonContent.Create(new { amountMinor }, options: Json),
        };
        if (key is { } value)
        {
            request.Headers.Add("Idempotency-Key", value.ToString());
        }

        return client.SendAsync(request, Ct);
    }

    private static async Task<StartedDto> StartedAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<StartedDto>(Json, Ct))!;
    }

    private Task<HttpResponseMessage> WebhookAsync(string checkoutId, string outcome, string signature = StubPaymentProvider.ValidSignature)
    {
        // Like the real provider: no cookies and no antiforgery token, only its own signature.
        var client = factory.CreateClientWithoutAntiforgery();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/billing/webhooks/stub")
        {
            Content = new StringContent($$"""{"checkoutId":"{{checkoutId}}","outcome":"{{outcome}}"}""", Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(StubPaymentProvider.SignatureHeader, signature);
        return client.SendAsync(request, Ct);
    }

    /// <summary>The stub's checkout URLs end with the checkout id.</summary>
    private static string CheckoutIdOf(StartedDto started) => started.CheckoutUrl!.Segments[^1];

    [Fact]
    public async Task Options_DescribeTheDonateForm()
    {
        using var client = factory.CreateClient();

        var options = await client.GetFromJsonAsync<OptionsDto>("/api/billing/options", Json, Ct);

        options!.Enabled.ShouldBeTrue();
        options.Provider.ShouldBe("stub");
        options.Currency.ShouldBe("eur");
        options.PresetsMinor.ShouldBe([100, 300, 500]);
        (options.MinMinor, options.MaxMinor).ShouldBe((100, 10_000));
    }

    [Fact]
    public async Task Donate_ReturnsTheProvidersCheckout_WithReturnUrlsToThisApp()
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("Origin", "https://play.guesswho.example");

        var started = await StartedAsync(await DonateAsync(client, 300, Guid.NewGuid()));

        started.CheckoutUrl!.Host.ShouldBe("checkout.stub.example");
        started.Donation.Status.ShouldBe(DonationStatus.Pending);
        started.Donation.EarnsBadge.ShouldBeFalse();
        var request = factory.Payments.Requests.Single(r => r.DonationId == started.Donation.Id);
        request.AmountMinor.ShouldBe(300);
        request.SuccessUrl.ShouldBe(new Uri($"https://play.guesswho.example/support/thanks?donation={started.Donation.Id}"));
    }

    [Fact]
    public async Task Donate_DoubleClick_CreatesOneDonationAndOneCheckout()
    {
        using var client = factory.CreateClient();
        var key = Guid.NewGuid();
        // Like the SPA: the session (and antiforgery token) is loaded at start-up, then the donate page loads
        // the options, which settles the player cookie.
        await client.GetAsync("/api/auth/me", Ct);
        await client.GetAsync("/api/billing/options", Ct);

        // Both clicks race to the database; its unique key on (player, idempotency key) lets only one in.
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => DonateAsync(client, 500, key)));

        var started = await Task.WhenAll(responses.Select(StartedAsync));
        started.Select(s => s.Donation.Id).Distinct().ShouldHaveSingleItem();
        started.Select(s => s.CheckoutUrl).Distinct().ShouldHaveSingleItem();
        factory.Payments.Requests.Where(r => r.DonationId == started[0].Donation.Id)
            .Select(r => r.IdempotencyKey).Distinct().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Donate_WithoutAnIdempotencyKey_IsRejected()
    {
        using var client = factory.CreateClient();

        var response = await DonateAsync(client, 300, key: null);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain("billing.idempotency_key_missing");
    }

    [Theory]
    [InlineData(50)]
    [InlineData(10_001)]
    public async Task Donate_OutOfRange_IsRejected(int amountMinor)
    {
        using var client = factory.CreateClient();

        var response = await DonateAsync(client, amountMinor, Guid.NewGuid());

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain("billing.amount_out_of_range");
    }

    [Fact]
    public async Task Donate_RequiresTheAntiforgeryToken()
    {
        using var client = factory.CreateClientWithoutAntiforgery();

        var response = await DonateAsync(client, 300, Guid.NewGuid());

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldContain("antiforgery.invalid");
    }

    [Fact]
    public async Task Webhook_SettlesTheDonation_AndASignedInDonorBecomesASupporter()
    {
        using var client = factory.CreateClient();
        (await client.PostAsJsonAsync(
            "/api/auth/register", new { username = "d_" + Guid.NewGuid().ToString("N")[..10], password = Password }, Json, Ct))
            .EnsureSuccessStatusCode();
        var started = await StartedAsync(await DonateAsync(client, 100, Guid.NewGuid()));
        started.Donation.EarnsBadge.ShouldBeTrue();
        (await SessionAsync(client)).User!.IsSupporter.ShouldBeFalse();

        (await WebhookAsync(CheckoutIdOf(started), "Paid")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var donation = await client.GetFromJsonAsync<DonationDto>($"/api/billing/donations/{started.Donation.Id}", Json, Ct);
        donation!.Status.ShouldBe(DonationStatus.Paid);
        donation.PaidAt.ShouldNotBeNull();
        (await SessionAsync(client)).User!.IsSupporter.ShouldBeTrue();
    }

    [Fact]
    public async Task Webhook_WithABadSignature_IsRejected()
    {
        using var client = factory.CreateClient();
        var started = await StartedAsync(await DonateAsync(client, 100, Guid.NewGuid()));

        (await WebhookAsync(CheckoutIdOf(started), "Paid", signature: "forged")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var donation = await client.GetFromJsonAsync<DonationDto>($"/api/billing/donations/{started.Donation.Id}", Json, Ct);
        donation!.Status.ShouldBe(DonationStatus.Pending);
    }

    [Fact]
    public async Task Webhook_ForAnotherProvider_IsNotFound()
    {
        var client = factory.CreateClientWithoutAntiforgery();

        var response = await client.PostAsync("/api/billing/webhooks/paypal", new StringContent("{}"), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Status_AsksTheProvider_WhenNoWebhookArrived()
    {
        using var client = factory.CreateClient();
        var started = await StartedAsync(await DonateAsync(client, 300, Guid.NewGuid()));
        factory.Payments.Outcomes[CheckoutIdOf(started)] = PaymentOutcome.Paid;

        var donation = await client.GetFromJsonAsync<DonationDto>($"/api/billing/donations/{started.Donation.Id}", Json, Ct);

        donation!.Status.ShouldBe(DonationStatus.Paid);
    }

    [Fact]
    public async Task Status_OfSomeoneElsesDonation_IsNotFound()
    {
        using var donor = factory.CreateClient();
        var started = await StartedAsync(await DonateAsync(donor, 300, Guid.NewGuid()));
        using var stranger = factory.CreateClient();
        await stranger.GetAsync("/api/billing/options", Ct);

        var response = await stranger.GetAsync($"/api/billing/donations/{started.Donation.Id}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static async Task<SessionDto> SessionAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<SessionDto>("/api/auth/me", Json, Ct))!;

    private sealed record OptionsDto(bool Enabled, string Provider, string Currency, List<int> PresetsMinor, int MinMinor, int MaxMinor);

    private sealed record StartedDto(DonationDto Donation, Uri? CheckoutUrl);

    private sealed record DonationDto(Guid Id, int AmountMinor, string Currency, DonationStatus Status, bool EarnsBadge, DateTimeOffset? PaidAt);

    private sealed record SessionDto(UserDto? User);

    private sealed record UserDto(string Username, bool IsSupporter);
}
