# Guess Who?

**Live: <https://guesswho.michalnovak.dev/>**

A daily famous-person guessing game. Ask yes/no questions, get **Yes / No / I don't know**, and name the person to win. Everyone gets the same person each day. Answers come from an LLM that is grounded in the person's Wikipedia article.

![The game page](./docs/screenshots/game.png)

## Features

- **Daily puzzle**: one person per UTC day, the same for everyone. The photo stays hidden until you guess the name; a countdown shows when the next person arrives.
- **Yes / No / I don't know**: ask up to 100 questions a day (200 characters each). Starter questions and a "How to play" card help new players.
- **Name guesses**: ask "Is it Marie Curie?" and get *Correct* or *No*. Full names, aliases, surnames alone, different case or diacritics and small typos are accepted.
- **Reveal and share**: a correct guess reveals the photo and name. **Share** copies a spoiler-free result (one coloured square per answer).
- **Play without an account**: anonymous progress is kept under a cookie and merged into your account when you sign up or log in.
- **Accounts and statistics**: streaks, solve rate, average questions, a questions-to-solve chart, the last 14 days, "faster than X% of players" and a top-10 leaderboard.
- **Admin dashboard** (`/admin`): see today's person, add people from a Wikipedia link or import 10, 25 or 50 recommended famous people at once (you untick the ones you don't want), schedule upcoming days, and track players and solve rates. Adding a person answers at once; the import runs in the background and its status updates live in the people table. See the [screenshots](./docs/screenshots/admin).
- **Mobile first**: a dark, responsive UI that works on phones and desktops.
- **Abuse protection**: per-IP rate limits, CSRF protection, strict security headers and a locked-down database network.
- **Observability**: metrics, traces and logs for admins in Grafana.
- **Continuous deployment**: every merge to `main` that passes CI is deployed to the live site.

## Architecture

![Architecture diagram](./docs/architecture.png)

The backend is a modular monolith. It has four modules (Catalog, Game, Identity, Statistics), each split into Domain, Application, Infrastructure and Contracts projects, and each with its own PostgreSQL schema. Slow work (downloading and summarizing an article) runs as jobs stored in PostgreSQL and handed to a background worker through an in-process channel; admins follow their status over server-sent events. Modules talk to each other only through their `*.Contracts` projects, and architecture tests enforce this. The frontend container serves the Angular build and proxies `/api` to the backend. The database is on an internal network with no internet access.

The full operational and API reference (deployment, observability, CI/CD setup, endpoints, caching, accounts) is in [docs/reference.md](./docs/reference.md).

## Technology

| Layer | Technology |
|---|---|
| Frontend | Angular 22 (Signals, NgRx SignalStore), TypeScript, Vitest |
| Backend | ASP.NET minimal APIs on .NET 10, EF Core, ASP.NET Identity (cookie sign-in, `User` and `Admin` roles), HybridCache |
| Database | PostgreSQL 18, one schema per module, EF Core migrations |
| AI | `Microsoft.Extensions.AI` with OpenRouter, Anthropic, OpenAI-compatible hosts or Ollama (configuration only) |
| Content | Wikipedia (MediaWiki REST API), AngleSharp for HTML to plain text |
| Local development | .NET Aspire (PostgreSQL, pgAdmin, backend and the Angular dev server in one command) |
| Testing | xUnit v3, Shouldly, NSubstitute, NetArchTest, Testcontainers |
| Observability | OpenTelemetry, Collector, Prometheus, Tempo, Loki, Grafana |
| Delivery | Docker Compose, nginx, GitHub Actions, Coolify |

## LLM pipeline

The model never browses the web and never sees the full article at question time.

1. **Import**: an admin adds a person by Wikipedia link. The backend saves the person with a queued import job and answers at once; a background worker then downloads the article and converts it to clean plain text (infobox facts first, references and navigation removed). It also stores the lead photo.
2. **Summarize**: a summarizer model condenses the article once into a compact JSON fact sheet that follows a fixed template. A person becomes playable only when their summary exists.
3. **Answer**: each question, name guesses included, goes to the answer engine together with the fact sheet. The engine replies `yes`, `no`, `dont_know` or `correct`.
4. **Check**: deterministic checks run on every reply. Anything that is not exactly one of the four values, anything that mentions the person's name and any error or timeout becomes *I don't know*.
5. **Cache**: the answer is cached for the day, keyed by the person, the summary and the normalised question, so repeated questions cost one LLM call.

The provider and model for both the summarizer and the answer engine are configuration only. Without any configuration the app uses a keyword-matching `Fake` engine, so you can run it without an API key. Details are in [docs/reference.md](./docs/reference.md#game-and-answer-engine).

## Running locally

### Prerequisites

- .NET SDK 10
- Node.js 24 LTS (or 26+) with npm
- Docker (for the Aspire containers and the integration tests)

### Start

Start Docker, then run the AppHost. It builds the backend, runs `npm install` for the frontend and starts everything:

```bash
dotnet run --project src/aspire/GuessWho.AppHost
```

From Visual Studio or Rider, open **`GuessWho.slnx`** at the repository root, set `GuessWho.AppHost` as the startup project and run it.

Open the Aspire dashboard with the login link the console prints (http://localhost:15180). The game is the `frontend` resource's URL. Under Aspire the admin password is generated once and stored in the AppHost's user-secrets as `Parameters:admin-password`; the dashboard also shows it under the backend's parameters. Log in as `admin`.

Out of the box the answer engine is the `Fake` keyword matcher. To use a real model, set it in the AppHost's user-secrets:

```bash
dotnet user-secrets set "AnswerEngine:Provider" "OpenRouter" --project src/aspire/GuessWho.AppHost
dotnet user-secrets set "AnswerEngine:Model" "google/gemini-2.5-flash-lite" --project src/aspire/GuessWho.AppHost
dotnet user-secrets set "Parameters:answer-engine-api-key" "<your key>" --project src/aspire/GuessWho.AppHost
```

The summarizer is configured the same way under `Catalog:Summarizer` (see the [reference](./docs/reference.md#knowledge-summaries)).

### Tests

```bash
dotnet test --solution GuessWho.slnx      # backend (Docker must be running)
cd src/frontend && npm test               # frontend
```

### Deploying

See [Deploy](./docs/reference.md#deploy-docker-compose) and [CI/CD](./docs/reference.md#cicd-github-actions--coolify) in the reference.

## Content and licence

The code is released under the [MIT licence](./LICENSE). Person articles and photos come from Wikipedia and Wikimedia Commons and stay under their own licences (mostly CC BY-SA); they are not part of this licence.
