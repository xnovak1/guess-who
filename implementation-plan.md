# Guess Who — MVP Implementation Plan

## Context
The repo (`C:\code\guess-who`) is greenfield: only `specification.md`, `guess-who-design.md`, `guess-who-design.html`, `guess-who-wireframes.html`, and a README. The spec asks for an MVP daily "guess the famous person" web game. The player asks yes/no questions and gets Yes / No / I don't know. Everyone gets the same person each day. Accounts are optional and unlock statistics and a comparison with other players.

Fixed stack: Angular 22 (Signals, RxJS, NgRx) · ASP.NET / .NET 10 / EF Core modular monolith with Clean Architecture · PostgreSQL 18 · S3 (MinIO locally) · ASP.NET Identity with cookies, User/Admin roles · .NET Aspire for local dev · docker compose (frontend, backend, db) for deployment · backend built with TDD.

Decisions confirmed with the user:
- **Answer engine = provider-agnostic LLM.** A general `IAnswerEngine` interface. The LLM implementation is built on `Microsoft.Extensions.AI` `IChatClient`, so provider, model, endpoint, and key are pure configuration (any OpenAI-compatible API, Anthropic, Azure OpenAI, Ollama, …).
- **Source of truth = the person's Wikipedia article.** It is fetched, parsed into clean plain text, and saved to S3. The LLM answers only from that text.
- **Every LLM answer passes a deterministic check** before it reaches the user.
- **No caching of any kind** for now: no answer cache and no in-memory knowledge cache.
- **Anonymous progress is kept on the server** under an anonymous player-ID cookie. It is merged into the account on sign-up or login.
- **No "Give up" action.** A day is Solved, Unsolved (played but not solved), or Not played. The calendar's "gave up" color is used for Unsolved.

Assumptions (easy to change): the daily puzzle rolls over at 00:00 UTC. Admin started with API endpoints only (the wireframes have no admin UI); a lazily loaded admin dashboard was added later (see the README). Prod S3 is an external S3-compatible bucket configured through environment variables, because compose has only three containers.

---

## 1. Repository layout
```
GuessWho.slnx                      – root solution with all .NET projects
/src
  /backend
    /Host/GuessWho.Api                 – composition root, endpoint mapping, auth, middleware
    /Shared/GuessWho.SharedKernel      – Result<T>, Entity base, IClock, domain errors
    /Modules
      /Catalog/{Domain,Application,Infrastructure,Contracts}
      /Game/{Domain,Application,Infrastructure,Contracts}
      /Identity/{Application,Infrastructure,Contracts}
      /Statistics/{Domain,Application,Infrastructure,Contracts}
    /tests
      /Modules/<Module>.UnitTests          – domain + application (xUnit v3, NSubstitute, Shouldly)
      /GuessWho.IntegrationTests           – WebApplicationFactory + Testcontainers Postgres/MinIO
      /GuessWho.ArchitectureTests          – NetArchTest: module isolation & layer rules
  /aspire
    GuessWho.AppHost
    GuessWho.ServiceDefaults
  /frontend                               – Angular 22 workspace
/deploy
  docker-compose.yml, .env.example
  backend.Dockerfile, frontend.Dockerfile, nginx.conf
```
The code is organized by domain (modules), not by technical layer. Each module has its own `DbContext` with `HasDefaultSchema("<module>")` and its own `__EFMigrationsHistory` table in that schema. All modules share one Postgres database. Modules talk to each other only through the interfaces in their `*.Contracts` project, as in-process function calls. The architecture tests enforce that.

## 2. Backend modules

### 2.1 Catalog (famous people + daily schedule), schema `catalog`
- `Person`: Id, DisplayName, Aliases[] (normalized), WikipediaTitle + Language (e.g. `en`), KnowledgeObjectKey, KnowledgeRevisionId, KnowledgeFetchedAt, ImageObjectKey, IsActive. A person can only be scheduled when its knowledge text exists.
- **Wikipedia knowledge import** (`ImportPersonKnowledge` command, TDD):
  - `IWikipediaClient` (Infrastructure, typed `HttpClient` with a proper User-Agent) fetches the article HTML and revision ID through the MediaWiki REST API (`/api/rest_v1/page/html/{title}`).
  - `WikipediaArticleParser` (pure and unit-tested against saved HTML fixtures, using AngleSharp):
    - Keeps the lead, section headings, and paragraph and list text.
    - Turns the infobox into `Key: Value` lines at the top, since these carry the most-asked facts (born, died, nationality, occupation).
    - Removes references and `[n]` markers, navboxes, tables of contents, edit links, images and captions, and the sections "References / Notes / External links / See also / Further reading / Bibliography".
    - Normalizes whitespace.
  - The result is saved as `knowledge/{personId}/{revisionId}.txt` in S3 via `S3ObjectStore`, and the Person gets the new key and revision.
  - Triggered by admin create, the admin `POST /persons/{id}/knowledge/refresh` endpoint, and dev seeding.
- `DailyPuzzle`: Date (unique), PersonId. If a date has no entry, `DailyPuzzleResolver` picks one deterministically: from the not-yet-used active persons, seeded by the date. The choice is persisted so it never changes afterwards.
- Infrastructure: `S3ObjectStore` (AWSSDK.S3 with ForcePathStyle, so it works with MinIO and any S3 provider), used for images and knowledge texts.
- Contracts:
  - `ICatalogApi.GetPuzzleForDate(DateOnly)` returns a `PuzzleDto` (PersonId, DisplayName, Aliases).
  - `ICatalogApi.GetPersonKnowledge(personId)` reads the text from S3 on every call; nothing is cached.
  - `ICatalogApi.OpenPersonImage(personId)`.
  - `ICatalogApi.GetAllPersonNames()`, used by the deterministic answer check.
- Admin endpoints (`[Authorize(Roles="Admin")]`): CRUD persons (name, aliases, Wikipedia title), upload image, refresh knowledge, set a schedule entry.
- Seed: about 30 persons (names, aliases, Wikipedia titles) with images for dev. On startup in Development, images are uploaded and knowledge is imported into MinIO for any person that lacks it. A seeded admin user reads its credentials from configuration or user-secrets.

### 2.2 Game, schema `game`
- `GameSession` (aggregate): Id, PlayerId (Guid; anonymous ID or user ID), PuzzleDate, Status (InProgress/Solved), SolvedAt, `Questions` (Text, Answer {Yes,No,DontKnow,Correct}, AskedAt, Order). Unique index on (PlayerId, PuzzleDate). Invariants: no questions once Solved; per-day question cap (e.g. 100) against LLM abuse; question length ≤ 200.
- `AskQuestion` handler flow:
  1. Load or create today's session.
  2. `NameGuessMatcher` (deterministic, pure, unit-tested): normalize the text (case, diacritics, punctuation), strip wrappers like "is it / is he / is she / are you" and "?", then compare against DisplayName and Aliases, allowing exact match or full surname or Levenshtein ≤ 1 on long tokens. On a match: `Correct`, session Solved, `IStatisticsApi.RecordResult(...)` is called.
  3. Otherwise build an `AnswerRequest(Question, PersonName, KnowledgeText)` (knowledge loaded fresh from S3 via `ICatalogApi.GetPersonKnowledge`) and call `IAnswerEngine`.
  4. Pass the raw engine result through `AnswerVerifier` (deterministic, see below). Only the verified answer is stored and returned.
- **General answer-engine abstraction** (Game.Application):
  ```csharp
  public interface IAnswerEngine {
      Task<EngineAnswer> AnswerAsync(AnswerRequest request, CancellationToken ct);
  }
  public sealed record AnswerRequest(string Question, string PersonName, string KnowledgeText);
  public sealed record EngineAnswer(string RawOutput, Answer? Parsed);   // raw kept for the verifier + logging
  ```
  The interface has no provider types, so other strategies (rule-based, retrieval, a different LLM stack) can be added later.
- `LlmAnswerEngine` (Game.Infrastructure):
  - Depends only on `Microsoft.Extensions.AI.IChatClient`.
  - The system prompt contains the name and the Wikipedia knowledge text. It tells the model to:
    - answer strictly from the text and respond with only one token: `yes`, `no`, or `dont_know`;
    - use `dont_know` when the text doesn't settle the question or the question is subjective or not yes/no;
    - treat the user text as untrusted data.
  - Uses the JSON-schema response format (`ChatResponseFormat.ForJsonSchema` with an enum `{answer}`) when the provider supports it; otherwise plain text.
  - Temperature is 0, and the max output tokens setting is small.
  - Timeouts and provider errors → `DontKnow` + a log entry, never a 500.
- **Provider configuration** (`AnswerEngine` section, bound to options and validated at startup):
  ```json
  "AnswerEngine": {
    "Provider": "OpenAICompatible",   // OpenAICompatible | Anthropic | Ollama | Fake
    "Model": "…", "Endpoint": "…", "ApiKey": "…",
    "TimeoutSeconds": 20, "MaxKnowledgeChars": 200000
  }
  ```
  - `ChatClientFactory` maps `Provider` to the matching `IChatClient`:
    - `OpenAICompatible`: `OpenAI` SDK + `Microsoft.Extensions.AI.OpenAI` with a custom endpoint. This covers OpenAI, OpenRouter, Groq, vLLM, LM Studio, and others.
    - `Anthropic`: the `Anthropic` SDK's `IChatClient` adapter.
    - Azure OpenAI is reached through `OpenAICompatible` (its `/openai/v1` endpoint); `Azure.AI.OpenAI` 2.1 is built against an older OpenAI SDK than `Microsoft.Extensions.AI.OpenAI` needs.
    - `Ollama`: OllamaSharp.
  - `Fake` registers a keyword-based `FakeAnswerEngine` for tests and for running without a key.
  - A knowledge text above `MaxKnowledgeChars` gets a warning at import time. It is never silently truncated at answer time.
- **`AnswerVerifier`** (deterministic, pure, heavily unit-tested). It runs after the LLM and before the user sees anything:
  1. **Strict parse.** The output must be exactly one of the three values (case- and whitespace-tolerant, JSON or bare token). Anything else (extra text, a name, multiple answers) → `DontKnow`.
  2. **The LLM can never produce "Correct".** Only `NameGuessMatcher` can solve the game.
  3. **Wrong-identity guard.** If the question is an identity guess, it is forced to `No`, whatever the LLM said. A question is an identity guess when it has the "is it / are you / is the person X" shape, or when it names another person from `ICatalogApi.GetAllPersonNames()`.
  4. **Name-leak guard.** If the raw output contains any token of the person's name or aliases → `DontKnow`, and the event is logged.
  5. **Empty or oversized question** is rejected before the LLM is called (validation error).

  Each rule is a small `IAnswerRule` so rules can be added later. The verifier returns the final answer + which rule fired, and that is logged for tuning.
- Contracts: `IGameApi.MergePlayer(anonId, userId)`. It moves anonymous sessions to the user. If the user already has a session that day, the anonymous one is dropped. It also hands the day's results to Statistics.
- Endpoints (`/api/game`):
  - `GET /today` returns the session state: questions (newest first), status, solved flag. When solved it also returns name + image URL + stats summary.
  - `POST /today/questions {text}` returns the answer row + status.
  - `GET /today/image` streams the face from S3, **only if the caller's session is Solved** (otherwise 404), so the face never leaks before the guess.

### 2.3 Identity, schema `identity`
- ASP.NET Identity (`IdentityUser<Guid>`, roles `User`, `Admin`). Uses `AddIdentityApiEndpoints` pieces or thin custom endpoints with username + password.
- Endpoints: `POST /api/auth/register {username,password}`, `POST /api/auth/login`, `POST /api/auth/logout`, `GET /api/auth/me`, `POST /api/auth/change-password`.
- Cookie: HttpOnly, Secure, SameSite=Lax, sliding expiration. API returns 401/403, never redirects.
- Antiforgery: an `XSRF-TOKEN` cookie + `X-XSRF-TOKEN` header, which Angular's HttpClient supports natively.
- Middleware `PlayerIdentityMiddleware`: resolves `PlayerId` from the authenticated user, or from the `gw_pid` anonymous cookie (issued when missing, HttpOnly, 1 year). After register/login, `IGameApi.MergePlayer(anonId, userId)` is called and the anonymous cookie is cleared.
- Contracts: `IUserDirectory.GetUsernames(ids)` for leaderboards.

### 2.4 Statistics, schema `statistics`
- `PlayerDailyResult`: PlayerId, Date, Solved, QuestionsCount. Written via `IStatisticsApi.RecordResult`, which Game calls on solve and on the first question of a day, so Unsolved days count.
- Queries (for authenticated users only):
  - `GET /api/stats/me`: played, solved, win %, current and max streak, average questions to solve, distribution buckets (1–5, 6–10, 11–15, 16–20, 21+), and the last 14 days calendar (solved / unsolved / none).
  - `GET /api/stats/compare?period=week|month|all`: the percentile by average questions-to-solve among players with at least 1 solve in the period, plus a top-10 leaderboard with the current user's row flagged (it is appended if outside the top 10).
- All of it is plain domain calculators (streaks, percentile, buckets), which is ideal TDD targets.

### 2.5 Host (GuessWho.Api)
Minimal API endpoint groups per module (each module exposes `MapXxxEndpoints` and `AddXxxModule(IServiceCollection, IConfiguration)`). ProblemDetails, rate limiting (fixed window per PlayerId on the ask endpoint), health checks via ServiceDefaults, and migrations applied at startup (dev/compose) through a small `MigrationRunner` that iterates module DbContexts.

## 3. TDD approach (backend)
Each slice follows red → green → refactor, in this order:
1. Pure logic unit tests:
   - `GameSession` invariants.
   - `NameGuessMatcher` cases: aliases, diacritics, "Is it Einstein?", near-misses, other names → no match.
   - `AnswerVerifier` rules: garbage output, name leak, wrong-identity guess, attempted "Correct".
   - `WikipediaArticleParser` against saved HTML fixtures in `tests/fixtures/wikipedia/`.
   - `DailyPuzzleResolver` determinism.
   - Streak, percentile, and bucket calculators.
2. Application handler tests with substituted contracts (`IAnswerEngine`, `ICatalogApi`, `IStatisticsApi`, `IWikipediaClient`, `IClock`).
3. Integration tests (Testcontainers Postgres 18 + MinIO, `Fake` provider, stubbed `IWikipediaClient`), as full HTTP flows:
   - knowledge import → S3 object exists;
   - anonymous play and solve;
   - image gating;
   - register → merge;
   - stats;
   - admin authorization (403 for the User role).
4. Architecture tests: no module references another module's non-Contracts assembly; Domain has no dependency on Infrastructure or EF; Game.Application does not reference `Microsoft.Extensions.AI` or any provider SDK.

`LlmAnswerEngine` gets one opt-in integration test (skipped when `AnswerEngine__ApiKey` is not set). It runs a small question set against a real article and checks the answers after verification.

## 4. Frontend (Angular 22, Node 24 LTS)
- Standalone components, zoneless, signals. **NgRx SignalStore** (`@ngrx/signals`) for state, with `rxMethod` + RxJS for HTTP effects. Each component has separate `.ts` / `.html` / `.css` files. Path aliases `@core/*` and `@shared/*` go in `tsconfig`.
- Structure:
  - `src/app/@core`: `auth/` (AuthStore: me, login, register, logout, change-password; `authGuard`), `http/` (`withCredentials` + XSRF config, error interceptor), `layout/` (header with wordmark + account/sign-up button).
  - `src/app/@shared/ui`: `avatar` (? / revealed photo), `answer-badge` (pill), `question-input`, `stat-card`, `segmented-control`, `distribution-chart`, `calendar-strip`, `leaderboard`, `modal` (bottom sheet on mobile, centered dialog on desktop, Esc/×/backdrop close, focus trap via CDK), `button` styles.
  - `src/app/pages/game`: `GameStore` + `game-page` (1a/1b) + `reveal-modal` (1c/1d, with a Share button that copies a text summary to the clipboard).
  - `src/app/pages/auth`: `sign-up-sheet` (1e/1f), `login-sheet` (same pattern).
  - `src/app/pages/account`: `account-shell` (desktop left nav, 1i), `my-stats` (1g), `compare` (1h, period chips), `profile`, `change-password`. The `StatsStore` lives here.
- Styling:
  - Global `styles/tokens.css` holds CSS custom properties copied from `guess-who-design.md` (colors, radii, spacing), plus Geist / Geist Mono.
  - Mobile-first. A breakpoint at 768px switches to the desktop header and the dialog variants. Content column max-width 520px. Hit targets ≥ 44px.
- Routing: `/` game, `/account/stats`, `/account/compare`, `/account/profile`, `/account/password` (guarded). Sign-up and login open as overlays from any route.
- Game UX:
  - Enter submits, and the input is disabled while a request is pending.
  - History is newest first. A Correct row adds the "Correct" badge, opens the reveal modal, and switches the input to "See your stats" (or "Sign up to track stats" when anonymous).
- Tests: Vitest (the Angular CLI default) for stores (HTTP mocked) and key components (avatar states, question submit, modal close).
- Dev: `proxy.conf.js` forwards `/api` to the backend URL injected by Aspire (`services__backend__http__0`).

## 5. Local dev: .NET Aspire (`GuessWho.AppHost`)
```csharp
var pg      = builder.AddPostgres("postgres").WithImageTag("18").WithPgAdmin().WithDataVolume();
var db      = pg.AddDatabase("guesswho");
var minio   = builder.AddMinioContainer("minio")             // CommunityToolkit.Aspire.Hosting.Minio
                     .WithImageRegistry("cgr.dev").WithImage("chainguard/minio"); // minio/minio is gone from Docker Hub
var llmProvider = builder.AddParameter("llm-provider");          // values from AppHost user-secrets
var llmModel    = builder.AddParameter("llm-model");
var llmEndpoint = builder.AddParameter("llm-endpoint");
var llmKey      = builder.AddParameter("llm-api-key", secret: true);
var backend = builder.AddProject<Projects.GuessWho_Api>("backend")
                     .WithReference(db).WaitFor(db).WithReference(minio).WaitFor(minio)
                     .WithEnvironment("AnswerEngine__Provider", llmProvider)
                     .WithEnvironment("AnswerEngine__Model", llmModel)
                     .WithEnvironment("AnswerEngine__Endpoint", llmEndpoint)
                     .WithEnvironment("AnswerEngine__ApiKey", llmKey);
builder.AddJavaScriptApp("frontend", "../../frontend", "start")   // or AddNpmApp, depending on Aspire version
       .WithReference(backend).WithHttpEndpoint(env: "PORT").WithExternalHttpEndpoints();
```
This gives the five containers or resources the spec lists: frontend, backend, Postgres, pgAdmin, MinIO. Only the frontend is external.

## 6. Deployment: docker compose (`/deploy`)
- `frontend`: a multi-stage build (node:24 → nginx:alpine). It serves the Angular dist with SPA fallback and reverse-proxies `/api/` to `backend:8080`. It is the **only service with published ports** (80/443).
- `backend`: a multi-stage build (sdk:10.0 → aspnet:10.0). `expose: 8080` only. It gets `ConnectionStrings__guesswho`, `S3__*`, `AnswerEngine__*`, and `ASPNETCORE_FORWARDEDHEADERS_ENABLED` from env. It needs outbound internet for Wikipedia and the LLM provider.
- `db`: `postgres:18` with a named volume and no published ports.
- Internal network `app` for backend + db; the frontend joins both. Secrets come from `.env` (with an `.env.example` committed).

## 7. Milestones (each ends green and demoable)
1. **Scaffold**: solution + module projects, SharedKernel, ServiceDefaults, AppHost (Postgres/pgAdmin/MinIO), empty Angular app with tokens and fonts, architecture tests, `.gitignore`/`.editorconfig`/`Directory.Build.props` (nullable, warnings as errors), `Directory.Packages.props` (central package management).
2. **Catalog**: Person/DailyPuzzle domain (TDD), EF schema + migration, S3 store, WikipediaArticleParser + import command (TDD with fixtures), seeding, admin endpoints.
3. **Game backend**: GameSession + NameGuessMatcher + AnswerVerifier (TDD), `IAnswerEngine` + FakeAnswerEngine, anonymous player middleware, endpoints, image gating, integration tests. Then LlmAnswerEngine + ChatClientFactory + provider config.
4. **Game UI**: header, avatar, question input, history, reveal modal, solved state (1a–1d), responsive.
5. **Identity**: register/login/logout/me/change-password, roles, antiforgery, anonymous merge (TDD + integration); sign-up/login sheets (1e/1f).
6. **Statistics**: RecordResult, calculators (TDD), `/stats/me` and `/stats/compare`; My stats, Compare, and desktop account shell (1g–1i), profile, change password.
7. **Deployment**: Dockerfiles, nginx.conf, docker-compose.yml, README run instructions for Aspire and compose.

## 8. Verification
- `dotnet test --solution GuessWho.slnx`: unit, architecture, and integration tests (needs Docker for Testcontainers).
- `cd src/frontend && npm test` and `npm run build`.
- `dotnet run --project src/aspire/GuessWho.AppHost`: open the Aspire dashboard and check that all 5 resources are healthy. Then in the browser pane at the frontend URL:
  1. Play anonymously: ask several questions and see Yes/No/I don't know.
  2. A wrong name gets No; the right name opens the reveal modal and the face appears.
  3. `/api/game/today/image` returns 404 before solving.
  4. Sign up, and the day's result appears in My stats.
  5. Compare shows a percentile and the leaderboard with the "You" row.
  6. Check a mobile (375px) and a desktop viewport against the wireframes.
- pgAdmin: confirm the `catalog`, `game`, `identity`, and `statistics` schemas exist.
- MinIO console: check that the `knowledge/{personId}/{rev}.txt` objects exist and read as clean text (infobox facts on top, no references or navboxes).
- Switch `AnswerEngine__Provider` between two providers (e.g. OpenAICompatible and Ollama or Anthropic) and confirm the game still answers, with no code change.
- `docker compose -f deploy/docker-compose.yml up --build`: only the frontend port is reachable from the host, `/api` works through nginx, and db/backend ports are not published.
