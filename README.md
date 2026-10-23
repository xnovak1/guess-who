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
    Modules/<Module>/      Billing, Catalog, Game, Identity, Statistics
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
| `minio`    | S3-compatible storage (Chainguard MinIO image)          |

All containers stop when the AppHost exits. Postgres and MinIO data is kept in the named Docker volumes `guesswho.apphost-*-postgres-data` and `guesswho.apphost-*-minio-data`. To start from a clean slate, delete those volumes with `docker volume rm`.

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

The backend is reachable only through the frontend's `/api` proxy. It still has outbound internet access for Wikipedia and the LLM provider. The database is on an internal network. Photos and knowledge texts go to an external S3-compatible bucket.

```bash
cp deploy/.env.example deploy/.env          # fill in passwords, S3 and the answer engine
docker compose -f deploy/docker-compose.yml up -d --build
```

Then open `http://<host>:8080` (or your `HTTP_PORT`).

- **Configuration:** everything comes from `deploy/.env`; see `deploy/.env.example` for every setting. The compose file maps them to the backend's settings (`S3__*`, `AnswerEngine__*`, `Catalog__Summarizer__*`, `Identity__Admin__*`, …). If S3 settings are missing, the backend stops at startup with a clear message.
- **First start:** migrations run automatically, the admin account is created (when `ADMIN_PASSWORD` is set), and the bundled famous people are imported from Wikipedia (`SEED_CATALOG`). The import takes a minute or two.
- **Data:** the volume `db-data` holds the database. `data-protection-keys` holds the keys of the sign-in and antiforgery cookies, so restarts do not sign anyone out.
- **HTTPS:** nginx speaks plain HTTP. Put a TLS-terminating proxy or load balancer in front; nginx passes its `X-Forwarded-Proto` on, so cookies are marked `Secure`. Client IPs for rate limiting come from `X-Forwarded-For`.
- **nginx:** sends a strict Content-Security-Policy and other security headers, caches hashed assets for a year and `index.html` never, and serves deep links like `/account/stats`.
- **Without an external bucket**, e.g. to try it on one machine, add the local MinIO override (set `MINIO_ROOT_PASSWORD` in `deploy/.env`):

  ```bash
  docker compose -f deploy/docker-compose.yml -f deploy/docker-compose.local-s3.yml up -d --build
  ```

## Observability (Grafana)

The backend sends its metrics, traces and logs over OTLP to an OpenTelemetry Collector, which forwards them to Prometheus (metrics), Tempo (traces) and Loki (logs). Admins look at them in Grafana. Each store keeps 7 days of data. Locally under Aspire, the same telemetry goes to the Aspire dashboard instead.

- **Access:** Grafana runs on its own subdomain. With Coolify, assign the domain (e.g. `https://grafana.example.com`) to the `grafana` service on port 3000. Then set `GRAFANA_URL` to it and `GRAFANA_COOKIE_SECURE=true`. Sign in as `GRAFANA_ADMIN_USER` (default `admin`) with `GRAFANA_ADMIN_PASSWORD`. That password only applies on Grafana's first start; change it in Grafana afterwards. Sign-up and anonymous access are off. Without Coolify, Grafana listens on `GRAFANA_PORT` (3000); `GRAFANA_BIND=127.0.0.1` keeps it off the public interface behind a reverse proxy.
- **Dashboard:** *Dashboards → Guess Who → Service overview* shows:
  - **HTTP API:** requests, errors and latency per route, rate limiting, sign-ins and registrations.
  - **LLM:** answer-engine and summarizer calls, latency, errors and tokens.
  - **Dependencies:** PostgreSQL, S3, Wikipedia and the LLM provider.
  - **Traces and logs:** a service graph, slow or failed requests, and warnings and errors.
  - **Runtime:** .NET CPU, memory, GC and thread pool.
  - **Telemetry pipeline:** the collector's own health.
- **Moving between metrics, traces and logs:**
  - The dots on the latency charts are exemplars. Click one to open that request's trace.
  - In a trace, *Logs for this span* shows its log lines.
  - In a log line, *View trace* opens its trace.
- **Configuration** lives in [`deploy/observability`](deploy/observability). [`deploy/observability.Dockerfile`](deploy/observability.Dockerfile) bakes it into the images, so a config change needs a rebuild (`docker compose … up -d --build`). The image versions are pinned there; their config formats change between major versions.
- **Changing a dashboard:**
  1. Edit it in Grafana.
  2. Export it as JSON (*Export → Export as JSON*, without "Export for sharing externally").
  3. Save the export over the file in `deploy/observability/grafana/dashboards/` (new dashboards go in the same folder).
  4. Keep the dashboard's `uid` stable.

  Grafana does not keep changes saved in its UI; the files are the source.
- **Retention:** `--storage.tsdb.retention.time` in `docker-compose.yml` (Prometheus), `block_retention` in `tempo.yaml`, `retention_period` in `loki.yaml`.
- **Privacy:** question texts, prompts and LLM answers are not recorded (the LLM telemetry runs without sensitive data). Logs can contain usernames and client IPs; they are deleted after 7 days.
- **CI:** [`deploy/observability/validate.sh`](deploy/observability/validate.sh) checks every config with the service's own validator. It also starts Grafana to check that the dashboards and data sources provision.

## CI/CD (GitHub Actions + Coolify)

| Workflow | Runs on | Does |
|---|---|---|
| [`ci.yml`](.github/workflows/ci.yml) | every pull request to `main` | backend tests (unit, architecture, integration with Testcontainers), frontend formatting/tests/build, both Docker images, compose validation; the **CI result** job sums them up |
| [`deploy.yml`](.github/workflows/deploy.yml) | every push to `main` (and manually) | runs the same CI on the merged code, then has Coolify deploy, waits until the deployment has finished and smoke-tests the live app |

Deployments run one at a time in merge order. A failed test or deployment shows as a failed run on the commit in `main`.

### One-time setup

1. **Only merge green pull requests.** Go to *Settings → Rules → Rulesets → New ruleset → Import a ruleset* and choose [`.github/rulesets/protect-main.json`](.github/rulesets/protect-main.json). The ruleset:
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
- Every question goes to the answer engine, name guesses included, grounded in the person's knowledge summary (a compact JSON fact sheet made from the Wikipedia article, see [Knowledge summaries](#knowledge-summaries)). The engine answers *Correct* when the player names the person (full name, alias or surname alone, as a bare name or in phrases like "Is it …?", tolerating case, diacritics and small typos) and *No* when they name someone else. The answer then passes deterministic checks:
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

To compare models on accuracy, latency and cost, run the opt-in performance test on Marie Curie's knowledge summary; see [src/backend/tests/GuessWho.PerformanceTests/README.md](src/backend/tests/GuessWho.PerformanceTests/README.md). Results go to `perf-results/`.

## Catalog (famous people)

- Each person links to an English (or other language) Wikipedia article. On create and on refresh, the backend downloads the article through the MediaWiki REST API. It turns the article into plain text: infobox facts first, then the sections, with references, navboxes, media and bibliography removed. The text is stored in S3 as `knowledge/{personId}/{revisionId}.txt`. Right after, the knowledge summarizer turns it into a compact JSON fact sheet, stored as `knowledge/{personId}/{revisionId}.summary.json`. The summary is the only source of truth for answers, and a person is playable only once it exists. People without a photo get the Wikipedia lead image, stored under `images/{personId}/…`.
- In the admin dashboard's **People** tab, **Add person** takes a pasted Wikipedia link (desktop or mobile, any language edition). The display name defaults to the article title without its disambiguation suffix (`Prince_(musician)` becomes "Prince"). Admins can list other accepted names, and can change them later by clicking a person's name. The same dialog makes a person inactive or deletes them, after a confirmation. Deleting also removes their article text, summary and photo from S3. People who have been scheduled as a daily puzzle cannot be deleted, because the game history refers to them; make them inactive instead. A guess counts as correct when it matches any accepted name, ignoring case. The same article cannot be added twice.
- In Development, the backend seeds the 30 people listed in `Catalog.Infrastructure/Seeding/persons.json` in the background on startup (`Catalog:Seed:Enabled`).
- Each UTC day has one puzzle. A day without a scheduled person gets one chosen and stored on first access: people never used before come first, then those used longest ago.
- Admin API (`Admin` role), under `/api/catalog/admin`:

| Method & path | Purpose |
|---|---|
| `GET/POST /persons`, `GET/PUT/DELETE /persons/{id}` | Manage people (name, aliases, Wikipedia language + title, active) |
| `POST /persons/from-wikipedia` | Add a person from an article link (`wikipediaUrl`, optional `displayName`, `aliases`); stores the article text and lead photo in S3 |
| `PUT /persons/{id}/image` | Upload a photo (raw body, `image/jpeg`, `image/png` or `image/webp`) |
| `GET /persons/{id}/image`, `GET /persons/{id}/knowledge`, `GET /persons/{id}/knowledge/summary` | Inspect stored photo / knowledge text / knowledge summary |
| `POST /persons/{id}/knowledge/refresh` | Re-import the latest Wikipedia revision and summarize it |
| `POST /persons/{id}/knowledge/summarize` | Summarize the stored article again (e.g. after a failure or a template change) |
| `GET /puzzles?from=&to=`, `PUT /puzzles/{yyyy-MM-dd}` | View / set the schedule (future days; today only before it is resolved) |

Schema changes use EF Core migrations per module:

```bash
dotnet ef migrations add <Name> --project src/backend/Modules/Catalog/GuessWho.Catalog.Infrastructure --startup-project src/backend/Modules/Catalog/GuessWho.Catalog.Infrastructure --output-dir Persistence/Migrations
```

The backend applies migrations on startup; turn this off with `Database:MigrateOnStartup=false`.

### Knowledge summaries

Whole Wikipedia articles can exceed 50k tokens, and the answer engine reads the knowledge on every question. So each article is condensed once, on import, into a JSON fact sheet that follows the same template for everyone. The summarizer is a separate model from the answer engine, configured in the `Catalog:Summarizer` section (`KNOWLEDGE_SUMMARIZER_*` in `deploy/.env`):

| Setting | Meaning |
|---|---|
| `Provider` | `Fake` (default; no LLM, the "summary" is the start of the article), `OpenRouter`, `OpenAICompatible`, `Anthropic`, `Ollama` |
| `Model`, `Endpoint`, `ApiKey` | As for the answer engine. The model must fit a whole article: use a context window of at least 128k tokens |
| `TimeoutSeconds` (300), `MaxOutputTokens` (8192), `Temperature`, `ReasoningEffort`, `UseJsonMode` (true) | Tuning |
| `TemplatePath` | Template file to use instead of the bundled one |
| `BackfillOnStartup` (true) | On startup, summarize every stored article that has no summary yet |

The template is [`Summaries/person-summary-template.json`](src/backend/Modules/Catalog/GuessWho.Catalog.Infrastructure/Summaries/person-summary-template.json) in `Catalog.Infrastructure`. Its keys are the fields every summary has; its values tell the model what to put there. Edit it freely (it must stay a JSON object), then call `POST /persons/{id}/knowledge/summarize` to redo existing summaries. In Docker, mount your own file and point `KNOWLEDGE_SUMMARIZER_TEMPLATE_PATH` at it to change the template without rebuilding.

If summarizing fails, the article is still stored and the import result carries `summaryError`. The person keeps any previous summary; a person without one is not playable until a refresh, `summarize` call or the next startup succeeds. Summarizer calls are traced under `GuessWho.Catalog.KnowledgeSummarizer`. For local development, use the AppHost's user-secrets as for the answer engine: `Catalog:Summarizer:Provider`, `Catalog:Summarizer:Model` and `Parameters:knowledge-summarizer-api-key`.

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

## Donations (Billing)

Players can make a one-time donation in euros: 1 €, 3 €, 5 € or their own amount from 1 € to 100 €. The reveal dialog links to the donate page (`/support`). Anyone can donate. A donation made while signed in earns a **supporter badge**, a heart shown next to the username in the header and on the leaderboard.

**Test mode only.** This is an experiment: the Stripe provider refuses live keys at startup, so no real money can move.

- **Flow:**
  1. The donate page starts a donation.
  2. The backend creates a hosted checkout at the payment provider and returns its URL, and the browser goes there.
  3. After paying, the provider sends the donor back to `/support/thanks?donation=<id>`.
  4. That page asks the backend until the payment is confirmed.

  The return URL proves nothing on its own, so a donation counts as paid only when the provider says so: by webhook, or when the backend asks the provider while the thank-you page polls. No card details reach the app, and the Content-Security-Policy needs no changes, because the payment page is the provider's own site.
- **Swappable provider:** the Billing module only knows the `IPaymentProvider` interface (create an idempotent checkout, look up its outcome, verify and read a webhook). Implementations live in `GuessWho.Billing.Infrastructure/Providers`, and `Billing:Provider` picks one:

  | `Billing:Provider` | What happens |
  |---|---|
  | `None` (default) | Donations are off; the link is hidden |
  | `Fake` (development) | No payment page: every donation counts as paid at once |
  | `Stripe` | [Stripe Checkout](https://docs.stripe.com/payments/checkout) in test mode; needs `Billing:Stripe:SecretKey` (`sk_test_…`) and, for webhooks, `Billing:Stripe:WebhookSecret` (`whsec_…`) |

- **No double payments:**
  - The browser creates an idempotency key (a UUID) once per donation attempt and sends it in the `Idempotency-Key` header. A double click, a retried request or the back button reuses it. Another amount, or an attempt that has ended, gets a new one.
  - A unique key on (player, idempotency key) in `billing.donations` turns concurrent repeats into one donation.
  - The backend passes its own key per donation to the provider (Stripe's `Idempotency-Key`), so the provider also returns the same checkout instead of creating a second one.
  - Webhooks may arrive more than once and out of order: a paid donation stays paid.
- **Endpoints** under `/api/billing`:

  | Method & path | Purpose |
  |---|---|
  | `GET /options` | Whether donations are on, the provider, the presets and limits |
  | `POST /donations` | Start a donation (`{ "amountMinor": 300 }` plus the `Idempotency-Key` header); returns the donation and the checkout URL. Rate limited per IP: `RateLimiting:DonationsPerMinute` (10) |
  | `GET /donations/{id}` | The player's own donation; while pending, asks the provider for news |
  | `POST /webhooks/{provider}` | Called by the provider. Exempt from the antiforgery check (`DisableAntiforgery()`); the provider's signature authenticates it |

- **Try Stripe locally:**
  1. Create a free Stripe account; it starts in test mode.
  2. Under Aspire, set the AppHost user-secrets: `Billing:Provider=Stripe`, `Parameters:stripe-secret-key=sk_test_…`.
  3. Forward webhooks with the [Stripe CLI](https://docs.stripe.com/stripe-cli): `stripe listen --forward-to localhost:5180/api/billing/webhooks/stripe`. It prints the signing secret; set it as `Parameters:stripe-webhook-secret`.
  4. Pay with the test card `4242 4242 4242 4242` (any future date, any CVC). `4000 0000 0000 0002` is declined, and `4000 0025 0000 3155` asks for 3-D Secure.

  Without the CLI it still works: the thank-you page asks Stripe directly.
- **Deployment:** set `DONATIONS_PROVIDER`, `STRIPE_SECRET_KEY` and `STRIPE_WEBHOOK_SECRET` in `deploy/.env`. In the Stripe dashboard, add a webhook endpoint `https://<your domain>/api/billing/webhooks/stripe` for the events `checkout.session.completed`, `checkout.session.async_payment_succeeded`, `checkout.session.async_payment_failed` and `checkout.session.expired`.

## Admin dashboard

Admins open **Admin dashboard** from the account menu (`/admin`). The route uses a `canMatch` guard, so the dashboard's code is only downloaded for users with the `Admin` role. It has four tabs:

| Tab | Shows |
|---|---|
| Today | Today's person (photo, aliases, Wikipedia, knowledge) and today's players, solves and average questions |
| People | Every person with their schedule status (today / planned / played / not assigned), last played and next planned date, times played, playable, active, photo, knowledge |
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

Screenshots: [docs/screenshots/admin](docs/screenshots/admin).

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
