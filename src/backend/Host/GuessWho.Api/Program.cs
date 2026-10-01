using System.Text.Json.Serialization;
using GuessWho.Catalog.Infrastructure;
using GuessWho.Game.Infrastructure;
using GuessWho.Identity.Infrastructure;
using GuessWho.SharedKernel;
using GuessWho.SharedKernel.Infrastructure;
using GuessWho.Statistics.Infrastructure;
using Microsoft.AspNetCore.Authentication.Cookies;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IClock, SystemClock>();

// Cookie authentication; the Identity module takes over sign-in in a later milestone.
// API clients get 401/403 instead of redirects to a login page.
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.Admin, policy => policy.RequireRole(Roles.Admin));

builder.Services
    .AddCatalogModule(builder.Configuration)
    .AddGameModule(builder.Configuration)
    .AddIdentityModule(builder.Configuration)
    .AddStatisticsModule(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapDefaultEndpoints();
app.MapCatalogEndpoints();
app.MapGameEndpoints();
app.MapIdentityEndpoints();
app.MapStatisticsEndpoints();

app.Run();

/// <summary>Entry point, exposed for integration tests.</summary>
public partial class Program;
