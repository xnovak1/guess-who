# Guess Who

A daily famous-person guessing game: ask yes/no questions, get **Yes / No / I don't know**, and name the person to win. Everyone gets the same person each day.

- Product spec: [specification.md](specification.md)
- UI design: [guess-who-design.md](guess-who-design.md), [wireframes](guess-who-wireframes.html)
- Implementation plan and milestones: [implementation-plan.md](implementation-plan.md)

## Repository layout

```
GuessWho.slnx              solution with every .NET project (open this in Visual Studio / Rider)
src/
  backend/                 .NET 10 modular monolith
    Host/GuessWho.Api      composition root (ASP.NET minimal APIs)
    Shared/                SharedKernel (Result, Error, Entity, IClock)
    Modules/<Module>/      Catalog, Game, Identity, Statistics
                           each split into Domain / Application / Infrastructure / Contracts
    tests/                 unit, architecture and integration tests
  aspire/                  .NET Aspire AppHost + ServiceDefaults (local development)
  frontend/                Angular 22 app (@core, @shared, pages)
```

Modules talk to each other only through their `*.Contracts` projects. Each module owns its own PostgreSQL schema in the shared database. Architecture tests in `src/backend/tests/GuessWho.ArchitectureTests` enforce both rules.

## Prerequisites

- .NET SDK 10
- Node.js 24 LTS (or 26+) with npm
- Docker (for Aspire containers and integration tests)

## Run locally (Aspire)

Start Docker, then run the AppHost. That's all; it builds the backend, runs `npm install` for the frontend, and starts everything:

```bash
dotnet run --project src/aspire/GuessWho.AppHost
```

From Visual Studio or Rider, open **`GuessWho.slnx` at the repo root** (not a single `.csproj`), set `GuessWho.AppHost` as the startup project, and run it. Under an IDE, Aspire asks the IDE to launch the backend, so the backend project must be loaded in the open solution. Otherwise the `backend` resource shows *Failed to start*.

Open the dashboard with the login link the console prints (dashboard at http://localhost:15180). The game is the `frontend` resource's URL. The dashboard shows these resources:

| Resource   | Purpose                                                 |
|------------|---------------------------------------------------------|
| `frontend` | Angular dev server; proxies `/api` to the backend       |
| `backend`  | ASP.NET API (`/health`, `/alive`, `/api/...`)           |
| `postgres` | PostgreSQL 18 (database `guesswho`), persistent volume  |
| `pgadmin`  | Web UI for the database                                 |
| `minio`    | S3-compatible storage (Chainguard MinIO image)          |

All containers stop when the AppHost exits. Postgres and MinIO data is kept in the named Docker volumes `guesswho.apphost-*-postgres-data` and `guesswho.apphost-*-minio-data`. To start from a clean slate, delete those volumes with `docker volume rm`.

Only one AppHost can run at a time: the backend (5180) and dashboard (15180) use fixed ports. If the `backend` resource fails, open its **Console logs** in the dashboard.

## Catalog (famous people)

- Each person links to an English (or other language) Wikipedia article. On create and on refresh, the backend downloads the article through the MediaWiki REST API. It turns the article into plain text: infobox facts first, then the sections, with references, navboxes, media and bibliography removed. The text is stored in S3 as `knowledge/{personId}/{revisionId}.txt`. That text is the only source of truth for answers. People without a photo get the Wikipedia lead image, stored under `images/{personId}/…`.
- In Development, the backend seeds the 30 people listed in `Catalog.Infrastructure/Seeding/persons.json` in the background on startup (`Catalog:Seed:Enabled`).
- Each UTC day has one puzzle. A day without a scheduled person gets one chosen and stored on first access: people never used before come first, then those used longest ago.
- Admin API (`Admin` role), under `/api/catalog/admin`:

| Method & path | Purpose |
|---|---|
| `GET/POST /persons`, `GET/PUT/DELETE /persons/{id}` | Manage people (name, aliases, Wikipedia language + title, active) |
| `PUT /persons/{id}/image` | Upload a photo (raw body, `image/jpeg`, `image/png` or `image/webp`) |
| `GET /persons/{id}/image`, `GET /persons/{id}/knowledge` | Inspect stored photo / knowledge text |
| `POST /persons/{id}/knowledge/refresh` | Re-import the latest Wikipedia revision |
| `GET /puzzles?from=&to=`, `PUT /puzzles/{yyyy-MM-dd}` | View / set the schedule (future days; today only before it is resolved) |

Schema changes use EF Core migrations per module:

```bash
dotnet ef migrations add <Name> --project src/backend/Modules/Catalog/GuessWho.Catalog.Infrastructure --startup-project src/backend/Modules/Catalog/GuessWho.Catalog.Infrastructure --output-dir Persistence/Migrations
```

The backend applies migrations on startup; turn this off with `Database:MigrateOnStartup=false`.

## Tests

Backend (unit, architecture, and integration tests; the integration tests start PostgreSQL and MinIO containers, so Docker must be running):

```bash
dotnet test --solution GuessWho.slnx
```

Frontend (Vitest):

```bash
cd src/frontend && npm test
```

The backend uses xUnit v3 on Microsoft.Testing.Platform, which [global.json](global.json) opts into. Development is test-driven: write the failing test first.
