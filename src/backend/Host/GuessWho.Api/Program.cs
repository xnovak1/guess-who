using GuessWho.Catalog.Infrastructure;
using GuessWho.Game.Infrastructure;
using GuessWho.Identity.Infrastructure;
using GuessWho.SharedKernel;
using GuessWho.Statistics.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IClock, SystemClock>();

builder.Services
    .AddCatalogModule(builder.Configuration)
    .AddGameModule(builder.Configuration)
    .AddIdentityModule(builder.Configuration)
    .AddStatisticsModule(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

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
