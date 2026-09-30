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

## Tests

Backend (unit, architecture, integration):

```bash
dotnet test --solution GuessWho.slnx
```

Frontend (Vitest):

```bash
cd src/frontend && npm test
```

The backend uses xUnit v3 on Microsoft.Testing.Platform, which [global.json](global.json) opts into. Development is test-driven: write the failing test first.
