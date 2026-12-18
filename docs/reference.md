# Guess Who: technical reference

The full operational and API reference. The [README](../README.md) has the overview.

A daily famous-person guessing game: ask yes/no questions, get **Yes / No / I don't know**, and name the person to win. Everyone gets the same person each day.

- UI design: [guess-who-design.md](../guess-who-design.md)

## Repository layout

```
GuessWho.slnx              solution with every .NET project (open this in Visual Studio / Rider)
src/
  backend/                 .NET 10 modular monolith
    Host/GuessWho.Api      composition root (ASP.NET minimal APIs)
    Shared/                SharedKernel (Result, Error, Entity, IClock)
    Modules/<Module>/      Catalog, Game, Identity, Statistics
                           each split into Domain / Application / Infrastructure / Contracts
    tests/                 unit, architecture, integration and (opt-in) performance tests
  aspire/                  .NET Aspire AppHost + ServiceDefaults (local development)
  frontend/                Angular 22 app (@core, @shared, pages)
deploy/                    Dockerfiles, nginx config and docker compose for deployment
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

All containers stop when the AppHost exits. Postgres data (including the catalog's article texts, summaries and photos) is kept in the named Docker volume `guesswho.apphost-*-postgres-data`. To start from a clean slate, delete it with `docker volume rm`.

Only one AppHost can run at a time: the backend (5180) and dashboard (15180) use fixed ports. If the `backend` resource fails, open its **Console logs** in the dashboard.

## Deploy (docker compose)

The deployment runs three app containers plus five for [observability](#observability-grafana). Only the frontend and Grafana publish a port:

| Service    | Image                                         | Network                     |
|------------|-----------------------------------------------|-----------------------------|
| `frontend` | nginx serving the Angular build; proxies `/api` | `default` (port `HTTP_PORT` → 8080) |
| `backend`  | ASP.NET API on 8080, non-root                  | `default`, `data`           |
| `db`       | PostgreSQL 18                                  | `data` (internal, no internet) |
| `grafana`  | Grafana with the Guess Who dashboards           | `default` (port `GRAFANA_PORT` → 3000) |
| `otel-collector`, `prometheus`, `tempo`, `loki` | telemetry pipeline and stores | `default`, no published ports |

The backend is reachable only through the frontend's `/api` proxy. It still has outbound internet access for Wikipedia and the LLM provider. The database is on an internal network. It also holds the photos and knowledge texts (see [Catalog storage](#catalog-storage)).

```bash
cp deploy/.env.example deploy/.env          # fill in passwords and the answer engine
docker compose -f deploy/docker-compose.yml up -d --build
```

Then open `http://<host>:8080` (or your `HTTP_PORT`).

- **Configuration:** everything comes from `deploy/.env`; see `deploy/.env.example` for every setting. The compose file maps them to the backend's settings (`AnswerEngine__*`, `Catalog__Summarizer__*`, `Identity__Admin__*`, …).
- **First start:** migrations run automatically, the admin account is created (when `ADMIN_PASSWORD` is set), and the bundled famous people are added (`SEED_CATALOG`). The [background import queue](#background-imports) then downloads and summarizes them, which takes a minute or two.
- **Data:** the volume `db-data` holds the database. `data-protection-keys` holds the keys of the sign-in and antiforgery cookies, so restarts do not sign anyone out.
- **HTTPS:** nginx speaks plain HTTP. Put a TLS-terminating proxy or load balancer in front; nginx passes its `X-Forwarded-Proto` on, so cookies are marked `Secure`. Client IPs for rate limiting come from `X-Forwarded-For`.
- **nginx:** sends a strict Content-Security-Policy and other security headers, caches hashed assets for a year and `index.html` never, and serves deep links like `/account/stats`. The import status stream (`/api/catalog/admin/import-jobs/events`) has a location of its own with response buffering off, so each server-sent event reaches the browser at once.

## Observability (Grafana)

The backend sends its metrics, traces and logs over OTLP to an OpenTelemetry Collector, which forwards them to Prometheus (metrics), Tempo (traces) and Loki (logs). Admins look at them in Grafana. Each store keeps 7 days of data. Locally under Aspire, the same telemetry goes to the Aspire dashboard instead.

- **Access:** Grafana runs on its own subdomain. With Coolify, assign the domain (e.g. `https://grafana.example.com`) to the `grafana` service on port 3000. Then set `GRAFANA_URL` to it and `GRAFANA_COOKIE_SECURE=true`. Sign in as `GRAFANA_ADMIN_USER` (default `admin`) with `GRAFANA_ADMIN_PASSWORD`. That password only applies on Grafana's first start; change it in Grafana afterwards. Sign-up and anonymous access are off. Without Coolify, Grafana listens on `GRAFANA_PORT` (3000); `GRAFANA_BIND=127.0.0.1` keeps it off the public interface behind a reverse proxy.
- **Dashboard:** *Dashboards → Guess Who → Service overview* shows:
  - **HTTP API:** requests, errors and latency per route, rate limiting, sign-ins and registrations.
  - **LLM:** answer-engine and summarizer calls, latency, errors and tokens.
  - **Dependencies:** PostgreSQL, Wikipedia and the LLM provider.
  - **Traces and logs:** a service graph, slow or failed requests, and warnings and errors.
  - **Runtime:** .NET CPU, memory, GC and thread pool.
  - **Telemetry pipeline:** the collector's own health.
- **Moving between metrics, traces and logs:**
  - The dots on the latency charts are exemplars. Click one to open that request's trace.
  - In a trace, *Logs for this span* shows its log lines.
  - In a log line, *View trace* opens its trace.
- **Configuration** lives in [`deploy/observability`](../deploy/observability). [`deploy/observability.Dockerfile`](../deploy/observability.Dockerfile) bakes it into the images, so a config change needs a rebuild (`docker compose … up -d --build`). The image versions are pinned there; their config formats change between major versions.
- **Changing a dashboard:**
  1. Edit it in Grafana.
  2. Export it as JSON (*Export → Export as JSON*, without "Export for sharing externally").
  3. Save the export over the file in `deploy/observability/grafana/dashboards/` (new dashboards go in the same folder).
  4. Keep the dashboard's `uid` stable.

  Grafana does not keep changes saved in its UI; the files are the source.
- **Retention:** `--storage.tsdb.retention.time` in `docker-compose.yml` (Prometheus), `block_retention` in `tempo.yaml`, `retention_period` in `loki.yaml`.
- **Privacy:** question texts, prompts and LLM answers are not recorded (the LLM telemetry runs without sensitive data). Logs can contain usernames and client IPs; they are deleted after 7 days.
- **CI:** [`deploy/observability/validate.sh`](../deploy/observability/validate.sh) checks every config with the service's own validator. It also starts Grafana to check that the dashboards and data sources provision.

## CI/CD (GitHub Actions + Coolify)

| Workflow | Runs on | Does |
|---|---|---|
| [`ci.yml`](../.github/workflows/ci.yml) | every pull request to `main` | backend tests (unit, architecture, integration with Testcontainers), frontend formatting/tests/build, both Docker images, compose validation; the **CI result** job sums them up |
| [`deploy.yml`](../.github/workflows/deploy.yml) | every push to `main` (and manually) | runs the same CI on the merged code, then has Coolify deploy, waits until the deployment has finished and smoke-tests the live app |

Put the **`skip-deploy`** label on a pull request to merge it without deploying (for example documentation-only changes). CI still runs on the merged code; only the deployment is skipped. The label must be on the pull request when it is merged. Manual runs always deploy.

Deployments run one at a time in merge order. A failed test or deployment shows as a failed run on the commit in `main`.

### One-time setup

1. **Only merge green pull requests.** Go to *Settings → Rules → Rulesets → New ruleset → Import a ruleset* and choose [`.github/rulesets/protect-main.json`](../.github/rulesets/protect-main.json). The ruleset:
   - requires a pull request for every change to `main`;
   - requires the **CI result** check to pass with the branch up to date;
   - blocks force pushes and deleting `main`.

   Rulesets on private repositories need GitHub Pro, Team or Enterprise.
2. **Coolify resource.** Create a *Docker Compose* resource from this repository, branch `main`, with the compose file `/deploy/docker-compose.yml`.
   - Fill in the environment variables Coolify lists (see `deploy/.env.example`). Set `HTTP_BIND=127.0.0.1`, so the port does not bypass Coolify's proxy.
   - Assign your domain to the `frontend` service on port 8080, and a subdomain to the `grafana` service on port 3000. Coolify's proxy then provides HTTPS for both. Set `GRAFANA_BIND=127.0.0.1` too.
   - **Turn off the resource's automatic deployment on push.** GitHub Actions deploys after the tests pass.
3. **Coolify API token.** In *Keys & Tokens → API tokens*, create a token with the *deploy* permission.
4. **GitHub environment.** Go to *Settings → Environments → New environment* and name it `production`. Add:
   - the variables `COOLIFY_URL`, `COOLIFY_RESOURCE_UUID` (from the resource's URL in Coolify) and `APP_URL`;
   - the secret `COOLIFY_TOKEN`.

   Optionally, add required reviewers there to approve each production deployment.

## Game and answer engine

- Players ask yes/no questions at `POST /api/game/today/questions`. The current state is at `GET /api/game/today`; the photo at `GET /api/game/today/image` is served only after the player has guessed the person.
- Anonymous players are identified by a random HttpOnly cookie (`gw_pid`); signed-in users play as themselves.
- Every question goes to the answer engine (through the [answer cache](#caching)), name guesses included, grounded in the person's knowledge summary (a compact JSON fact sheet made from the Wikipedia article, see [Knowledge summaries](#knowledge-summaries)). The engine answers *Correct* when the player names the person (full name, alias or surname alone, as a bare name or in phrases like "Is it …?", tolerating case, diacritics and small typos) and *No* when they name someone else. The answer then passes deterministic checks:
  - output that is not exactly yes/no/dont_know/correct becomes *I don't know*;
  - output that mentions the person's name is discarded (*I don't know*);
  - engine errors and timeouts become *I don't know*.
- Limits: 100 questions per day, 200 characters per question, and `RateLimiting:QuestionsPerMinute` (30) questions per minute per client IP.
- The game page (`src/frontend/src/app/pages/game`) keeps its state in an NgRx `GameStore`. A correct guess opens the reveal dialog and switches the page to the solved state. **Share** copies a spoiler-free summary (one coloured square per answer), or opens the native share sheet where one exists.

The LLM provider is configuration only (`AnswerEngine` section):

| Setting | Meaning |
|---|---|
| `Provider` | `Fake` (default; keyword matching, no LLM), `OpenRouter`, `Jev` (TypeSafe's decision model via OpenRouter), `OpenAICompatible` (OpenAI, Azure OpenAI `/openai/v1`, Groq, vLLM, LM Studio, …), `Anthropic`, `Ollama` |
| `Model` | Model or deployment id, e.g. `google/gemini-2.5-flash-lite` or `typesafe/jev-1.13` (OpenRouter), `gpt-5.1`, `claude-opus-5-5`, `llama3.3` |
| `Endpoint` | API base URL; needed for non-OpenAI OpenAI-compatible hosts, defaults to `https://openrouter.ai/api/v1` for OpenRouter, OpenRouter's decisions URL for Jev and `http://localhost:11434` for Ollama |
| `ApiKey` | Required for OpenAI, Anthropic, OpenRouter and Jev (an OpenRouter key); optional for self-hosted servers |
| `TimeoutSeconds`, `MaxOutputTokens`, `Temperature`, `ReasoningEffort`, `UseJsonSchema` | Tuning; `Temperature` and `ReasoningEffort` (`None` … `ExtraHigh`) are sent only when set, since some models reject them |

Jev generates no text: it picks `yes`, `no` or `dont_know` with a probability, so its answers never need parsing. Its request is limited to roughly 32k tokens of knowledge text, which the summaries stay well below.

For local development, put the settings in the AppHost's user-secrets; the AppHost passes them to the backend:

```bash
dotnet user-secrets set "AnswerEngine:Provider" "Anthropic" --project src/aspire/GuessWho.AppHost
```

```bash
dotnet user-secrets set "AnswerEngine:Model" "claude-opus-5-5" --project src/aspire/GuessWho.AppHost
```

```bash
dotnet user-secrets set "Parameters:answer-engine-api-key" "<your key>" --project src/aspire/GuessWho.AppHost
```

LLM calls are traced (`GuessWho.Game.AnswerEngine` source), so their latency and token usage show up in the Aspire dashboard. To check a real provider, set `AnswerEngine__Provider`, `AnswerEngine__Model` and `AnswerEngine__ApiKey` as environment variables and run the integration tests; `LiveAnswerEngineTests` then calls the model, which costs money. Otherwise those tests are skipped.

To compare models on accuracy, latency and cost, run the opt-in performance test on Marie Curie's knowledge summary; see [src/backend/tests/GuessWho.PerformanceTests/README.md](../src/backend/tests/GuessWho.PerformanceTests/README.md). Results go to `perf-results/`.

## Catalog (famous people)

- Each person links to an English (or other language) Wikipedia article. Creating a person (or changing their article) and refreshing their knowledge queue a [background import](#background-imports); the request answers at once. The import downloads the article through the MediaWiki REST API. It turns the article into plain text: infobox facts first, then the sections, with references, navboxes, media and bibliography removed. The text is stored as `knowledge/{personId}/{revisionId}.txt` (see [Catalog storage](#catalog-storage)). Right after, the knowledge summarizer turns it into a compact JSON fact sheet, stored as `knowledge/{personId}/{revisionId}.summary.json`. The summary is the only source of truth for answers, and a person is playable only once it exists. People without a photo get the Wikipedia lead image, stored under `images/{personId}/…`.
- In the admin dashboard's **People** tab, **Add person** takes a pasted Wikipedia link (desktop or mobile, any language edition). The dialog confirms at once and follows the import live; the table's **Import** column shows every person's latest job (*Queued*, *Importing…*, *Imported*, or *Failed* with the reason and a **Retry** button). The display name defaults to the article title without its disambiguation suffix (`Prince_(musician)` becomes "Prince"). Admins can list other accepted names, and can change them later by clicking a person's name. The same dialog makes a person inactive or deletes them, after a confirmation. Deleting also removes their article text, summary and photo. People who have been scheduled as a daily puzzle cannot be deleted, because the game history refers to them; make them inactive instead. A guess counts as correct when it matches any accepted name, ignoring case. The same article cannot be added twice.
- In Development, the backend seeds the 30 people listed in `Catalog.Infrastructure/Seeding/persons.json` on startup (`Catalog:Seed:Enabled`) and queues their imports.
- Each UTC day has one puzzle. A day without a scheduled person gets one chosen and stored on first access: people never used before come first, then those used longest ago.
- Admin API (`Admin` role), under `/api/catalog/admin`:

| Method & path | Purpose |
|---|---|
| `GET/POST /persons`, `GET/PUT/DELETE /persons/{id}` | Manage people (name, aliases, Wikipedia language + title, active). Creating, or changing the article, answers with `{ person, import }`, where `import` is the queued job. `GET /persons/{id}` includes the latest job |
| `POST /persons/from-wikipedia` | Add a person from an article link (`wikipediaUrl`, optional `displayName`, `aliases`); `201 Created` at once, with the queued import job |
| `POST /persons/recommendations` | Recommend `count` (1–50) famous people who are not in the catalog yet: `[{ name, wikipediaTitle, wikipediaUrl }]`. Nothing is saved. See [Recommendations](#recommendations) |
| `POST /persons/recommendations/import` | Add the accepted people (`{ people: [{ wikipediaUrl, displayName }] }`, at most 50) and queue their imports; answers with `{ wikipediaUrl, person, error }` for each, so one failure does not stop the others |
| `PUT /persons/{id}/image` | Upload a photo (raw body, `image/jpeg`, `image/png` or `image/webp`) |
| `GET /persons/{id}/image`, `GET /persons/{id}/knowledge`, `GET /persons/{id}/knowledge/summary` | Inspect stored photo / knowledge text / knowledge summary |
| `POST /persons/{id}/knowledge/refresh` | Queue re-importing the latest Wikipedia revision and summarizing it; `202 Accepted` with the job |
| `POST /persons/{id}/knowledge/summarize` | Queue summarizing the stored article again (e.g. after a failure or a template change); `202 Accepted` with the job |
| `GET /import-jobs/{id}` | One import job: `kind` (`Import`/`Summarize`), `status` (`Queued`/`Running`/`Succeeded`/`Failed`), `attempts`, `error`, timestamps |
| `GET /import-jobs/events` | Server-sent events: an `import` event (the job as JSON) each time a job is queued, starts or finishes, and an empty `heartbeat` every 20 s |
| `GET /puzzles?from=&to=`, `PUT /puzzles/{yyyy-MM-dd}` | View / set the schedule (future days; today only before it is resolved) |

Schema changes use EF Core migrations per module:

```bash
dotnet ef migrations add <Name> --project src/backend/Modules/Catalog/GuessWho.Catalog.Infrastructure --startup-project src/backend/Modules/Catalog/GuessWho.Catalog.Infrastructure --output-dir Persistence/Migrations
```

The backend applies migrations on startup; turn this off with `Database:MigrateOnStartup=false`.

### Background imports

Downloading an article and summarizing it can take minutes with a real LLM, so it never runs inside a request. Each piece of work is a **job** stored in PostgreSQL, so a job survives restarts:

| Column of `catalog.person_import_jobs` | Meaning |
|---|---|
| `id`, `person_id` | The job and its person; deleting the person deletes their jobs (`ON DELETE CASCADE`) |
| `kind` | `Import` (download the article, and the lead photo of a person without one, then summarize) or `Summarize` (summarize the stored article again) |
| `status` | `Queued` → `Running` → `Succeeded` or `Failed` |
| `attempts`, `error_code`, `error_description`, `created_at`, `started_at`, `finished_at` | Progress and outcome |

How a job runs:

1. **Queue.** The API saves the job in the same transaction as the change that needs it (for example the new person), then hands its id to an in-process `Channel<Guid>` and answers. A job still queued for the same work is reused instead of adding another; a queued `Import` also covers a `Summarize`.
2. **Run.** The `ImportWorker` hosted service reads the channel with `Catalog:Imports:Workers` (2) loops. A worker claims a job with one atomic `UPDATE … SET status = 'Running' WHERE status = 'Queued'`, so a job never runs twice at once, then runs it and stores the outcome. An import whose article was stored but whose summary failed counts as failed: the person is not playable yet.
3. **Recover.** On startup the worker puts jobs left `Running` by a stopped process back to `Queued` and picks up every queued job. With `Catalog:Summarizer:BackfillOnStartup` it also queues a summary for each stored article without one. Every `Catalog:Imports:SweepInterval` (1 minute) it reads the queued jobs from the database again, in case one never reached the channel.
4. **Report.** Each change of a job is published to the admins' server-sent events stream. The People table and the add dialog update their import status from it, reload the row's other columns when a job finishes, and reload everything after the stream reconnects.

Failed jobs are not retried automatically; **Retry** in the People table (or `refresh` / `summarize`) queues a new one. The channel and the event stream are per process: with several backend instances, each runs the jobs it reads from the shared table, but an admin sees live updates only from the instance their stream is connected to (the sweep and a reload still show the truth).

### Recommendations

**Recommend people** on the People tab fills the catalog in bulk: the admin asks for 10, 25 or 50 people, unticks the ones they don't want, and the rest are added and imported like people added one by one.

1. **Propose.** With a summarizer model configured (`Catalog:Summarizer`), that model is asked for well-known people from many fields (science, sport, music, film, literature, art, history, politics, business, exploration, …), mixed across eras, regions and genders, with their English Wikipedia titles. Everyone already in the catalog (display names and aliases) is listed as excluded. With the `Fake` summarizer, people come from a built-in list of 160 instead.
2. **Check.** All proposed titles are looked up in one MediaWiki Action API request per 50 titles, following redirects. Missing pages, disambiguation pages and articles already in the catalog (also under another title) are dropped. If too few remain, the model is asked again for the rest, up to three times.
3. **Import.** The accepted people are added with the names shown in the list, each with a queued import job.

Model failures, timeouts (`Catalog:Summarizer:TimeoutSeconds`) and an unreachable Wikipedia answer `503` with a problem code such as `recommendations.failed` or `wikipedia.unavailable`.

### Catalog storage

Article texts, summaries and photos are stored in PostgreSQL, in `catalog.stored_objects` (about 20 MB for the whole catalog), behind the `IObjectStore` interface:

| Column | Meaning |
|---|---|
| `key` (PK) | `knowledge/{personId}/{revisionId}.txt`, `….summary.json` or `images/{personId}/{id}.{ext}`; `catalog.persons` refers to it in `knowledge_object_key`, `summary_object_key` and `image_object_key` |
| `person_id` | The person the object belongs to (from the key); deleting the person deletes their objects (`ON DELETE CASCADE`) |
| `content` | The bytes (`bytea`). PostgreSQL compresses the texts automatically |
| `content_type`, `size_bytes`, `updated_at` | Metadata |

The objects are read through their own connection pool, separate from EF Core, so storing one never saves other pending changes. Players rarely cause a read: the [catalog cache](#caching) serves the day's summary and photo from memory.

### Knowledge summaries

Whole Wikipedia articles can exceed 50k tokens, and the answer engine reads the knowledge on every question. So each article is condensed once, on import, into a JSON fact sheet that follows the same template for everyone. The summarizer is a separate model from the answer engine, configured in the `Catalog:Summarizer` section (`KNOWLEDGE_SUMMARIZER_*` in `deploy/.env`):

| Setting | Meaning |
|---|---|
| `Provider` | `Fake` (default; no LLM, the "summary" is the start of the article), `OpenRouter`, `OpenAICompatible`, `Anthropic`, `Ollama` |
| `Model`, `Endpoint`, `ApiKey` | As for the answer engine. The model must fit a whole article: use a context window of at least 128k tokens |
| `TimeoutSeconds` (300), `MaxOutputTokens` (8192), `Temperature`, `ReasoningEffort`, `UseJsonMode` (true) | Tuning |
| `TemplatePath` | Template file to use instead of the bundled one |
| `BackfillOnStartup` (true) | On startup, queue a summary job for every stored article that has no summary yet and no unfinished job |

The template is [`Summaries/person-summary-template.json`](../src/backend/Modules/Catalog/GuessWho.Catalog.Infrastructure/Summaries/person-summary-template.json) in `Catalog.Infrastructure`. Its keys are the fields every summary has; its values tell the model what to put there. Edit it freely (it must stay a JSON object), then call `POST /persons/{id}/knowledge/summarize` to redo existing summaries. In Docker, mount your own file and point `KNOWLEDGE_SUMMARIZER_TEMPLATE_PATH` at it to change the template without rebuilding.

If summarizing fails, the article is still stored and the job fails with the summarizer's error. The person keeps any previous summary; a person without one is not playable until a retry, a `summarize` call or the summary queued on the next startup succeeds. Summarizer calls are traced under `GuessWho.Catalog.KnowledgeSummarizer`. For local development, use the AppHost's user-secrets as for the answer engine: `Catalog:Summarizer:Provider`, `Catalog:Summarizer:Model` and `Parameters:knowledge-summarizer-api-key`.

## Caching

Everyone plays the same person each day, so the backend caches what every player reads, using [`HybridCache`](https://learn.microsoft.com/aspnet/core/performance/caching/hybrid). Entries live until the UTC day ends (plus 5 minutes for requests from just before midnight).

- **Catalog** (`CatalogCache`): the day's puzzle (person id, name, aliases), the knowledge summary and the photo. Without the cache, every question would read the database. Missing data is never cached. Every admin change invalidates the person's entries and the cached puzzles, and scheduling a day invalidates that day. This covers renaming, activating, re-importing, re-summarizing, a new photo and deleting. Re-summarizing keeps the summary's object key, so invalidation can't rely on keys.
- **Answers** (`CachingAnswerEngine`): one engine call per distinct question per day. Players asking the same question at the same moment wait for the same call. The key is a hash of the day, the person's name, the knowledge summary and the question, ignoring letter case, spacing and closing punctuation. A new summary or a new day therefore never gets an old answer. Failed calls (timeouts, provider errors) are not kept.

The cache is in memory only. To share it between several backend instances, register an `IDistributedCache` in the host, e.g. Redis with `builder.Services.AddStackExchangeRedisCache(...)`. HybridCache then uses it as a second level with no other code changes. Each instance keeps catalog entries in its own memory for at most 5 minutes (`CatalogCache.LocalExpiration`), which bounds how long an instance can miss another instance's invalidation.

## Accounts (Identity)

- Accounts are optional: a username (3–20 characters: letters, digits, `.`, `_`, `-`) and a password of at least 8 characters. They are stored with ASP.NET Identity in the `identity` schema and have the roles `User` and `Admin`.
- Endpoints under `/api/auth`:

| Method & path | Purpose |
|---|---|
| `GET /me` | The signed-in user (or `null`); also issues the antiforgery token |
| `POST /register`, `POST /login` | Create an account / sign in (rate limited per IP: `RateLimiting:AuthAttemptsPerMinute`) |
| `POST /logout` | Sign out |
| `POST /change-password` | Change the password (signed in) |

- The session is an HttpOnly `gw_auth` cookie (SameSite=Lax, 30 days, sliding). The API answers 401/403 instead of redirecting. Five wrong passwords lock the account for five minutes.
- Signing up or logging in moves the games played anonymously to the account. For a day played both ways, the further game is kept: solved beats unsolved, then more questions wins, and a tie keeps the account's game. Afterwards the anonymous `gw_pid` cookie is removed.
- CSRF: every state-changing `/api` request must echo the `XSRF-TOKEN` cookie in the `X-XSRF-TOKEN` header. Angular does this automatically, and the SPA refetches a stale token once and retries.
- Administrator: on startup, the backend creates `Identity:Admin:Username` (default `admin`) with `Identity:Admin:Password` when a password is configured. Under Aspire, the password is generated once and stored in the AppHost user-secrets as `Parameters:admin-password`. You can also find it in the dashboard under the backend's parameters.

## Statistics

- After every answered question, the Game module reports the player's day to the Statistics module: date, solved or not, and number of questions. The report is an idempotent upsert (`statistics.player_daily_results`), so a lost report is corrected by the next question. When an anonymous player signs in, their days move to the account together with their games. If the statistics are empty on startup but games exist, they are rebuilt from the games once.
- Endpoints (signed in only):

| Method & path | Purpose |
|---|---|
| `GET /api/stats/me` | Played, solved %, current and best streak, average questions, questions-to-solve buckets (1–5, 6–10, 11–20, 21+), the last 14 days |
| `GET /api/stats/compare?period=today\|week\|all` | "Faster than X% of players", plus a top-10 leaderboard by average questions on solved days, with your own row |

- A streak counts consecutive solved days; today stays open until it is over. The percentile compares you with every player who solved in the period, anonymous players included. The leaderboard lists registered players only, with shared ranks for equal scores.
- In the app, signed-in players reach these pages from the account menu (`/account/stats`), alongside Profile and Change password.

## Admin dashboard

Admins open **Admin dashboard** from the account menu (`/admin`). The route uses a `canMatch` guard, so the dashboard's code is only downloaded for users with the `Admin` role. It has four tabs:

| Tab | Shows |
|---|---|
| Today | Today's person (photo, aliases, Wikipedia, knowledge) and today's players, solves and average questions |
| People | Every person with their schedule status (today / planned / played / not assigned), last played and next planned date, times played, playable, active, photo, knowledge. **Add person** adds one from a Wikipedia link; **Recommend people** suggests 10, 25 or 50 famous people to review and import at once |
| Games | Today first, then the upcoming days (the next 30 plus any later scheduled day); past days with a toggle. Players, solved, solve rate, average questions. Upcoming days can be assigned a person |
| Statistics | Players today (registered vs. anonymous) and which registered players played, players per day over the last 14 days, registered users, all-time totals and catalog size |

All tables are paged, sorted and filtered on the server. Admin-only endpoints (`page`, `pageSize`, `sort`, `desc` plus per-list filters):

| Method & path | Purpose |
|---|---|
| `GET /api/catalog/admin/dashboard/today` | Today's puzzle (resolved like the first game of the day) and its summary |
| `GET /api/catalog/admin/dashboard/persons` | People overview; filters `search`, `status`, `active`, `playable` |
| `GET /api/catalog/admin/dashboard/games` | Game days; filters `includePast`, `search`, `from`, `to` |
| `GET /api/stats/admin/overview` | Key figures for the Statistics tab |
| `GET /api/stats/admin/today/players` | Registered players of today; filters `search`, `solved` |

Screenshots: [docs/screenshots/admin](screenshots/admin).

## Tests

Backend (unit, architecture, and integration tests; the integration tests start PostgreSQL containers, so Docker must be running):

```bash
dotnet test --solution GuessWho.slnx
```

Frontend (Vitest):

```bash
cd src/frontend && npm test
```

The backend uses xUnit v3 on Microsoft.Testing.Platform, which [global.json](../global.json) opts into. Development is test-driven: write the failing test first.
