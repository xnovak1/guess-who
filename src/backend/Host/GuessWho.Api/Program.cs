using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using GuessWho.Billing.Infrastructure;
using GuessWho.Catalog.Infrastructure;
using GuessWho.Game.Infrastructure;
using GuessWho.Identity.Infrastructure;
using GuessWho.SharedKernel;
using GuessWho.SharedKernel.Infrastructure;
using GuessWho.Statistics.Infrastructure;
using Microsoft.AspNetCore.DataProtection;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IClock, SystemClock>();

// The data protection keys encrypt the sign-in and antiforgery cookies. In a container they must outlive
// restarts (DataProtection:KeysPath on a volume), or every restart signs everybody out.
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("GuessWho");
if (builder.Configuration["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

// Authentication (the sign-in cookie) is set up by the Identity module.
builder.Services.AddApiAntiforgery();
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.Admin, policy => policy.RequireRole(Roles.Admin));

// Per client IP budgets per minute: questions may call a paid LLM API (RateLimiting:QuestionsPerMinute),
// sign-in attempts are capped against password guessing (RateLimiting:AuthAttemptsPerMinute), and starting a
// donation calls the payment provider (RateLimiting:DonationsPerMinute).
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(RateLimitPolicies.GameQuestions, context => PerIpPerMinute(context, "RateLimiting:QuestionsPerMinute", 30));
    options.AddPolicy(RateLimitPolicies.Auth, context => PerIpPerMinute(context, "RateLimiting:AuthAttemptsPerMinute", 10));
    options.AddPolicy(RateLimitPolicies.Donations, context => PerIpPerMinute(context, "RateLimiting:DonationsPerMinute", 10));
});

builder.Services
    .AddCatalogModule(builder.Configuration)
    .AddGameModule(builder.Configuration)
    .AddIdentityModule(builder.Configuration)
    .AddStatisticsModule(builder.Configuration)
    .AddBillingModule(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseApiAntiforgery();
app.UseAuthorization();
app.UseRateLimiter();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapDefaultEndpoints();
app.MapCatalogEndpoints();
app.MapGameEndpoints();
app.MapIdentityEndpoints();
app.MapStatisticsEndpoints();
app.MapBillingEndpoints();

app.Run();

static RateLimitPartition<string> PerIpPerMinute(HttpContext context, string setting, int defaultLimit) =>
    RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = context.RequestServices.GetRequiredService<IConfiguration>().GetValue(setting, defaultLimit),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        });

/// <summary>Entry point, exposed for integration tests.</summary>
public partial class Program;
