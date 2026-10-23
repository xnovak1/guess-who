var builder = DistributedApplication.CreateBuilder(args);

// Containers stop with the AppHost; their data lives in named Docker volumes and survives restarts.

// Database: PostgreSQL 18 with pgAdmin; each backend module owns its own schema in this database.
var postgres = builder.AddPostgres("postgres")
    .WithImageTag("18")
    .WithDataVolume()
    .WithPgAdmin();

var database = postgres.AddDatabase("guesswho");

// S3-compatible object storage for avatar images and Wikipedia knowledge texts.
// MinIO no longer publishes images to Docker Hub; Chainguard's build is a maintained drop-in.
var minio = builder.AddMinioContainer("minio")
    .WithImageRegistry("cgr.dev")
    .WithImage("chainguard/minio")
    .WithImageTag("latest")
    .WithDataVolume();

var backend = builder.AddProject<Projects.GuessWho_Api>("backend")
    .WithReference(database)
    .WaitFor(database)
    .WithReference(minio)
    .WaitFor(minio)
    .WithHttpHealthCheck("/health");

// Administrator account "admin". The password is generated once and kept in the AppHost user-secrets
// (Parameters:admin-password); see it in the dashboard under the backend's parameters.
var adminPassword = builder.AddParameter(
    "admin-password",
    new GenerateParameterDefault { MinLength = 16, Special = false },
    secret: true,
    persist: true);
backend
    .WithEnvironment("Identity__Admin__Username", "admin")
    .WithEnvironment("Identity__Admin__Password", adminPassword);

// Answer engine (LLM) settings come from the AppHost configuration, e.g. user-secrets:
//   AnswerEngine:Provider / Model / Endpoint, and the key as Parameters:answer-engine-api-key.
// Without them the backend uses its keyword-matching fake engine.
foreach (var setting in builder.Configuration.GetSection("AnswerEngine").GetChildren())
{
    if (setting.Value is not null && setting.Key != "ApiKey")
    {
        backend.WithEnvironment($"AnswerEngine__{setting.Key}", setting.Value);
    }
}

if (!string.IsNullOrEmpty(builder.Configuration["Parameters:answer-engine-api-key"]))
{
    backend.WithEnvironment("AnswerEngine__ApiKey", builder.AddParameter("answer-engine-api-key", secret: true));
}

// Knowledge summarizer (LLM that turns articles into compact fact sheets), configured the same way:
//   Catalog:Summarizer:Provider / Model / Endpoint, and the key as Parameters:knowledge-summarizer-api-key.
// Without them the backend uses its fake summarizer.
foreach (var setting in builder.Configuration.GetSection("Catalog:Summarizer").GetChildren())
{
    if (setting.Value is not null && setting.Key != "ApiKey")
    {
        backend.WithEnvironment($"Catalog__Summarizer__{setting.Key}", setting.Value);
    }
}

if (!string.IsNullOrEmpty(builder.Configuration["Parameters:knowledge-summarizer-api-key"]))
{
    backend.WithEnvironment(
        "Catalog__Summarizer__ApiKey", builder.AddParameter("knowledge-summarizer-api-key", secret: true));
}

// Donations: the backend's development settings use the fake payment provider. For Stripe (test mode), set in
// the AppHost user-secrets Billing:Provider=Stripe and the keys as Parameters:stripe-secret-key and
// Parameters:stripe-webhook-secret (from `stripe listen --forward-to localhost:5180/api/billing/webhooks/stripe`).
foreach (var setting in builder.Configuration.GetSection("Billing").GetChildren())
{
    if (setting.Value is not null)
    {
        backend.WithEnvironment($"Billing__{setting.Key}", setting.Value);
    }
}

if (!string.IsNullOrEmpty(builder.Configuration["Parameters:stripe-secret-key"]))
{
    backend.WithEnvironment("Billing__Stripe__SecretKey", builder.AddParameter("stripe-secret-key", secret: true));
}

if (!string.IsNullOrEmpty(builder.Configuration["Parameters:stripe-webhook-secret"]))
{
    backend.WithEnvironment(
        "Billing__Stripe__WebhookSecret", builder.AddParameter("stripe-webhook-secret", secret: true));
}

// Angular dev server. It is the only resource meant to be reached from outside; it proxies /api to the backend.
builder.AddJavaScriptApp("frontend", "../../frontend", "start")
    .WithReference(backend)
    .WaitFor(backend)
    .WithHttpEndpoint(env: "PORT")
    .WithExternalHttpEndpoints();

builder.Build().Run();
