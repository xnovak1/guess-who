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

// Angular dev server. It is the only resource meant to be reached from outside; it proxies /api to the backend.
builder.AddJavaScriptApp("frontend", "../../frontend", "start")
    .WithReference(backend)
    .WaitFor(backend)
    .WithHttpEndpoint(env: "PORT")
    .WithExternalHttpEndpoints();

builder.Build().Run();
