using Microsoft.Extensions.Options;

namespace GuessWho.Billing.Infrastructure.Providers;

public enum PaymentProviderKind
{
    /// <summary>Donations are switched off; the donate link is hidden.</summary>
    None,

    /// <summary>Every checkout is paid at once, without any payment service; for development and tests.</summary>
    Fake,

    /// <summary>Stripe Checkout, in test mode only (live keys are refused).</summary>
    Stripe,
}

/// <summary>Which payment provider takes donations. Bound from the <c>Billing</c> configuration section.</summary>
public sealed class BillingOptions
{
    public const string SectionName = "Billing";

    public PaymentProviderKind Provider { get; set; } = PaymentProviderKind.None;

    // Blank values count as unset: deployments pass every setting as an environment variable, often empty.

    /// <summary>
    /// Public base URL of the app (e.g. <c>https://guesswho.example.com/</c>), which the payment page sends the
    /// donor back to. When unset, the browser's <c>Origin</c> header is used.
    /// </summary>
    public string? PublicUrl { get; set => field = Blank(value); }

    public StripeOptions Stripe { get; set; } = new();

    internal static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}

public sealed class StripeOptions
{
    /// <summary>Secret API key of a Stripe test-mode account (<c>sk_test_…</c> or a restricted <c>rk_test_…</c>).</summary>
    public string? SecretKey { get; set => field = BillingOptions.Blank(value); }

    /// <summary>
    /// Signing secret of the webhook endpoint (<c>whsec_…</c>), from the Stripe dashboard or <c>stripe listen</c>.
    /// Without it webhooks are rejected and donations are settled only when the donor's thank-you page asks.
    /// </summary>
    public string? WebhookSecret { get; set => field = BillingOptions.Blank(value); }
}

internal sealed class ValidateBillingOptions : IValidateOptions<BillingOptions>
{
    public ValidateOptionsResult Validate(string? name, BillingOptions options)
    {
        var failures = new List<string>();

        if (options.PublicUrl is not null
            && !(Uri.TryCreate(options.PublicUrl, UriKind.Absolute, out var uri)
                 && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)))
        {
            failures.Add("Billing:PublicUrl must be an absolute http(s) URL.");
        }

        if (options.Provider == PaymentProviderKind.Stripe)
        {
            var key = options.Stripe.SecretKey;
            if (key is null)
            {
                failures.Add("Billing:Stripe:SecretKey is required for provider Stripe.");
            }
            else if (!key.StartsWith("sk_test_", StringComparison.Ordinal) && !key.StartsWith("rk_test_", StringComparison.Ordinal))
            {
                // Donations are an experiment: never let a live key (real money) in by accident.
                failures.Add("Billing:Stripe:SecretKey must be a test-mode key (sk_test_… or rk_test_…); live keys are refused.");
            }

            if (options.Stripe.WebhookSecret is { } secret && !secret.StartsWith("whsec_", StringComparison.Ordinal))
            {
                failures.Add("Billing:Stripe:WebhookSecret must be a webhook signing secret (whsec_…).");
            }
        }

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }
}
