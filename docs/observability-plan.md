# Observability with Grafana: Plan

**User story.** As an admin, I want a Grafana dashboard where I can monitor the metrics and traces of Guess Who, so that I can see how the system behaves in production and find the cause when it misbehaves.

## 1. Where we are today

| Area | State |
|---|---|
| Instrumentation | `GuessWho.ServiceDefaults/Extensions.cs` sets up OpenTelemetry. **Traces:** ASP.NET Core (`/health` and `/alive` filtered out), HttpClient, the app's own `GuessWho.*` sources. **Metrics:** ASP.NET Core, HttpClient, .NET runtime and the `GuessWho.*` meters. **Logs:** go through OpenTelemetry. |
| LLM telemetry | Both LLM clients are wrapped with `Microsoft.Extensions.AI`'s `UseOpenTelemetry`, under `GuessWho.Game.AnswerEngine` and `GuessWho.Catalog.KnowledgeSummarizer`. They emit `gen_ai.*` spans plus the `gen_ai.client.operation.duration` and `gen_ai.client.token.usage` metrics. |
| Custom metrics | **None.** `AddMeter("GuessWho.*")` is registered, but no module creates a `Meter`. |
| Database / S3 | Npgsql spans and metrics are not collected. S3 calls appear only as generic outgoing HTTP spans. |
| Export | OTLP is used only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set. Aspire sets it for local development, so everything shows up in the Aspire dashboard. The production compose file does not set it, so **production telemetry goes nowhere.** |
| Resource | `service.name` is not set in compose. Production data would arrive as `unknown_service:dotnet`. |

So the backend is already mostly instrumented. The main work is to **give production a telemetry backend and a Grafana instance**, then **add domain metrics and dashboards** that answer an admin's questions.

## 2. Target architecture

Decided: **self-hosted**, Grafana on **its own subdomain with Grafana's own login**, **no alerts**, **7 days of retention for everything**, **logs included**.

```
                       ┌──────────────── docker compose (deploy/) ─────────────────┐
 browser ──► frontend ─┼─► backend ──OTLP metrics──► Prometheus ◄── span metrics,  │
   (nginx)             │           ──OTLP traces───► Tempo  ──────── service graph │
                       │           ──OTLP logs─────► Loki                          │
 admin ──HTTPS (Coolify)─► grafana ──queries──► Prometheus / Tempo / Loki          │
                       └───────────────────────────────────────────────────────────┘
```

That means **four new services**: one store per signal plus Grafana. There is no OpenTelemetry Collector. All three stores take OTLP natively, and the backend's OTLP exporter can send each signal to its own endpoint (`OTEL_EXPORTER_OTLP_TRACES_ENDPOINT`, `…_METRICS_ENDPOINT`, `…_LOGS_ENDPOINT`).

- **Prometheus 3** stores metrics. It takes OTLP natively (`--web.enable-otlp-receiver`), keeps exemplars (`--enable-feature=exemplar-storage`) so latency panels link to traces, and accepts remote-write from Tempo.
- **Grafana Tempo** stores traces. Its metrics generator produces span metrics and a **service graph** (backend → Postgres, S3, Wikipedia, LLM provider).
- **Grafana Loki** stores logs. Logs carry `trace_id`, so you can jump trace → logs and logs → trace.
- **Grafana** gets its data sources and dashboards from files in the repository, so they are reviewed in pull requests and reproduced on every deployment.

### Why not fewer services?

Metrics, traces and logs need different storage and different query languages (PromQL, TraceQL, LogQL), so there is one store each. The options for going below four, and why they were not chosen:

| Option | Services | Why not |
|---|---|---|
| **Separate stores, no collector (chosen)** | 4 | |
| Separate stores + OpenTelemetry Collector | 5 | The collector adds central batching, filtering, sampling and receivers for Postgres/nginx metrics. None of that is needed now: health checks are already filtered in the app, and the SDK batches. It can be added later without changing the app (just point the endpoints at it). |
| `grafana/otel-lgtm` (collector, Prometheus, Tempo, Loki and Grafana in one image) | 1 | Grafana describes it as an image for development, demos and testing. It turns on anonymous admin access by default, which would have to be overridden reliably, because Grafana is public. Retention and config are harder to control, and all parts can only be upgraded together. A good fit for **local development** (see phase 4), not for production. |
| One general-purpose store (ClickHouse with Grafana's ClickHouse plugin, or OpenObserve) | 2–3 | No PromQL. Grafana's ready-made correlations (exemplars, trace → logs, service graph) and community dashboards assume Prometheus, Tempo and Loki. It would be more custom work for a small saving. |

The four services need roughly 0.8–1.2 GB RAM together at this app's traffic. With 7 days of retention, disk use stays small (expect well under 5 GB).

### Grafana access

Grafana gets its own subdomain through Coolify (for example `grafana.<domain>`). It has its own admin login, sign-up and anonymous access are off, and the password is `GRAFANA_ADMIN_PASSWORD` in `.env`.

**Networking constraint (from `docker-compose.yml`).** A service that Coolify's Traefik routes to must be on **exactly one** network, or Traefik intermittently returns 504 errors. So `grafana` gets no `networks:` key, just like `frontend`. Prometheus, Tempo and Loki also stay on `default`, so the backend and Grafana can reach them. None of the three publishes a port or has a Coolify domain, so only Grafana is reachable from outside.

## 3. Work breakdown

The work is split into phases. Each phase ends in a pull request that can be shipped on its own, and **phase 1 already fulfils the user story.**

### Phase 1: Telemetry pipeline and a first dashboard (MVP)

**Deployment (`deploy/`)**

- Add four new services to `deploy/docker-compose.yml`. Each has a pinned image version (no `latest`), `restart: unless-stopped`, a memory limit and a named volume.
  - **`prometheus`** (`prom/prometheus`) is started with these flags:
    - `--web.enable-otlp-receiver` and `--web.enable-remote-write-receiver`
    - `--enable-feature=exemplar-storage`
    - `--storage.tsdb.retention.time=${TELEMETRY_RETENTION_DAYS:-7}d`

    In `prometheus.yml`, set `otlp.promote_resource_attributes` (`service.name`, `service.instance.id`, `deployment.environment`) so these become labels.
  - **`tempo`** (`grafana/tempo`) keeps traces on local storage and receives OTLP over HTTP on 4318. Set the block retention to 168h. Turn on the metrics generator (`service-graphs`, `span-metrics`) and have it remote-write to Prometheus.
  - **`loki`** (`grafana/loki`) runs as a single binary with filesystem storage. It takes OTLP at `/otlp/v1/logs`. Set retention to 168h, with the compactor's retention turned on.
  - **`grafana`** (`grafana/grafana`) gets this environment:
    - `GF_SECURITY_ADMIN_PASSWORD=${GRAFANA_ADMIN_PASSWORD:?…}`
    - `GF_USERS_ALLOW_SIGN_UP=false` and `GF_AUTH_ANONYMOUS_ENABLED=false`
    - `GF_SERVER_ROOT_URL=${GRAFANA_URL}` and `GF_SECURITY_COOKIE_SECURE=true`

    Port 3000 is published only through `GRAFANA_BIND`/`GRAFANA_PORT`, which work like `HTTP_BIND`/`HTTP_PORT` for hosts without Coolify. With Coolify, you assign the subdomain to the `grafana` service on port 3000.
- The backend's environment (HTTP/protobuf, one endpoint per signal):
  ```yaml
  OTEL_SERVICE_NAME: guesswho-backend
  OTEL_RESOURCE_ATTRIBUTES: deployment.environment=${DEPLOY_ENVIRONMENT:-production}
  OTEL_EXPORTER_OTLP_PROTOCOL: http/protobuf
  OTEL_EXPORTER_OTLP_METRICS_ENDPOINT: http://prometheus:9090/api/v1/otlp/v1/metrics
  OTEL_EXPORTER_OTLP_TRACES_ENDPOINT: http://tempo:4318/v1/traces
  OTEL_EXPORTER_OTLP_LOGS_ENDPOINT: http://loki:3100/otlp/v1/logs
  ```
- Config files go in a new folder, `deploy/observability/`:
  ```
  deploy/observability/
    prometheus.yml
    tempo.yaml
    loki.yaml
    grafana/provisioning/datasources/datasources.yaml   # Prometheus, Tempo, Loki, cross-linked
    grafana/provisioning/dashboards/dashboards.yaml     # file provider → folder "Guess Who"
    grafana/dashboards/*.json
  ```
- The data sources are linked to each other:
  - Prometheus exemplars → Tempo, by `trace_id`.
  - Tempo → Loki (trace to logs, by `trace_id`).
  - Tempo → Prometheus (span metrics, service graph).
  - Loki's derived field `trace_id` → Tempo.
- `deploy/.env.example`: add `GRAFANA_ADMIN_PASSWORD`, `GRAFANA_URL`, `TELEMETRY_RETENTION_DAYS` (7) and `DEPLOY_ENVIRONMENT`, each with comments in the style of the existing ones.

**Backend (`src/aspire/GuessWho.ServiceDefaults/Extensions.cs`)**

- Today the OTLP exporter is turned on only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set. Also turn it on when any of the per-signal endpoints is set. Aspire keeps working as before, because it sets the general endpoint.
- Add `.AddSource("Npgsql")` and `.AddMeter("Npgsql")` to collect database spans and pool/command metrics. Using the names instead of the `Npgsql.OpenTelemetry` package keeps ServiceDefaults free of a Npgsql dependency. Check that the architecture tests still pass.
- Add the built-in ASP.NET Core / .NET meters that the instrumentation package does not register by itself:
  - `Microsoft.AspNetCore.RateLimiting`: rejections by the question and auth limiters.
  - `Microsoft.AspNetCore.Identity`: sign-ins and lockouts (new in .NET 10).
  - `Microsoft.AspNetCore.Diagnostics`: unhandled exceptions.
  - `Microsoft.EntityFrameworkCore`.
- Turn on trace-based exemplars (`metrics.SetExemplarFilter(ExemplarFilterType.TraceBased)`).
- Make sure `service.name` falls back to `guesswho-backend` when `OTEL_SERVICE_NAME` is missing (`ConfigureResource(r => r.AddService(...))`), so no data shows up as `unknown_service`.
- Keep `EnableSensitiveData` **off** on the LLM telemetry. Question text, prompts and the day's person must not end up in traces or logs. They would spoil the puzzle for anyone with Grafana access, and they could hold personal data.

**First dashboard: "Guess Who · Service overview"**

- Request rate, error rate (5xx and 4xx separately) and p50/p95/p99 latency, per route (`http.route`), from `http_server_request_duration_seconds`, with exemplars.
- Active requests, rate-limiter rejections and unhandled exceptions.
- Runtime: CPU, working set, GC heap and collections, and thread-pool queue length.
- Outgoing HTTP by host (Wikipedia, S3, LLM provider): rate, errors and latency.
- Database: Npgsql command duration and rate, and connection pool use.
- Recent errors: a Loki logs panel at level `Error` and above.
- A "Recent slow / failed traces" table (Tempo TraceQL: `{ status = error } || { duration > 2s }`) and the Tempo service graph.

**Docs:** add an "Observability" section to the README covering how to reach Grafana, where the config lives, how to change retention and how to add a dashboard.

### Phase 2: Domain metrics and product dashboards

Write the metrics test-first, like the rest of the backend. Each module owns its `Meter` (named `GuessWho.<Module>`, so the existing `AddMeter("GuessWho.*")` picks it up). The meters are created through `IMeterFactory` in the module's Infrastructure layer, and the Application layer records through a small interface (for example `IGameMetrics`) so the domain does not depend on telemetry. Unit tests use `MetricCollector<T>` from `Microsoft.Extensions.Diagnostics.Testing`.

| Meter | Instrument | Tags (low cardinality only) |
|---|---|---|
| `GuessWho.Game` | `guesswho.game.questions` (counter) | `answer` = yes/no/dont_know/correct, `player.kind` = anonymous/registered |
| | `guesswho.game.answer_fallbacks` (counter) | `reason` = invalid_output/name_leak/error/timeout |
| | `guesswho.game.games_started`, `guesswho.game.games_solved` (counters) | `player.kind` |
| | `guesswho.game.questions_to_solve` (histogram) | none |
| | `guesswho.game.daily_limit_reached` (counter) | none |
| `GuessWho.Catalog` | `guesswho.catalog.knowledge_imports` (counter), `…import.duration` (histogram) | `outcome` = success/failure, `trigger` = create/refresh/seed |
| | `guesswho.catalog.summaries` (counter) | `outcome` |
| | `guesswho.catalog.persons` (observable gauge) | `state` = active/playable/unplayable |
| | `guesswho.catalog.puzzle_auto_assigned` (counter) | none |
| `GuessWho.Identity` | `guesswho.identity.registrations`, `…logins`, `…anonymous_merges` (counters) | `outcome` |

**Never** use player id, username, person id/name, question text or IP as a metric tag. They make series numbers explode, and the person name would spoil the puzzle. Per-entity detail belongs in traces (as span attributes, without spoilers) or in the admin dashboard's statistics.

Add spans where traces are currently opaque: a `GuessWho.Game` activity around "ask question" (attributes: question length, answer, fallback reason) and a `GuessWho.Catalog` activity around "import person" (Wikipedia fetch → text extraction → S3 put → summarize).

**Dashboards**

- **"Guess Who · Gameplay":** questions per minute, answer mix, games started vs. solved, solve rate, distribution of questions to solve, anonymous vs. registered, daily-limit hits, rate-limit rejections.
- **"Guess Who · LLM":** for the answer engine and the summarizer separately, latency p50/p95, error/timeout rate, fallback reasons, input/output tokens per minute per model (`gen_ai.request.model`), and **estimated cost**: tokens × price per million, set as dashboard variables.
- **"Guess Who · Catalog":** imports and summaries (success/failure), playable vs. unplayable people (an empty or nearly empty pool is a production risk), Wikipedia and S3 latency and errors.

### Phase 3 (optional): Infrastructure metrics

There are no alerts (decided). This phase only adds infrastructure metrics, and only if the dashboards show that they are needed.

- **PostgreSQL metrics** with `postgres_exporter`, using a read-only monitoring role. It is a fifth service and needs the internal `data` network. It publishes no ports.
- **nginx metrics:** `stub_status` on an internal-only location, scraped by Prometheus through `nginx-prometheus-exporter`. This shows request and connection counts at the edge, including requests that never reach the backend.
- If more than one exporter is wanted, an OpenTelemetry Collector with its `postgresql`, `nginx` and `docker_stats` receivers can replace them all. The collector then also becomes the backend's OTLP endpoint: change three environment variables, not the app.

### Phase 4: Optional improvements

- A **"Monitoring" link** in the admin dashboard's tab bar, pointing at the configured Grafana URL. This is a frontend change, so its pull request needs screenshots (desktop + 390 px), as `CLAUDE.md` requires.
- **Local Grafana under Aspire:** an opt-in AppHost switch (`Observability:Grafana=true`) that adds the all-in-one `grafana/otel-lgtm` container (fine for development) and points the backend's OTLP at it instead of the Aspire dashboard. Dashboards can then be built and tested locally against real data.
- **Frontend real-user monitoring** (Grafana Faro): web vitals, JS errors, front-to-back traces. This needs CSP changes in `deploy/nginx` and an endpoint reachable from browsers (Grafana Alloy or a collector). Weigh it against privacy before starting.
- **Sampling** once traffic makes trace storage noticeable: head sampling in the SDK (`OTEL_TRACES_SAMPLER=parentbased_traceidratio`), or tail sampling in a collector to keep all errors and slow traces. At today's volume, keep 100%.

## 4. Testing and CI

- **Unit tests** (test-first): every domain metric is recorded with the right value and tags (`MetricCollector<T>`), and no forbidden tags appear.
- **Integration test:** with an in-memory OTel exporter on the `WebApplicationFactory`, asking a question produces the expected span tree (HTTP → game span → `gen_ai` span) and the `guesswho.game.questions` metric.
- **Unit test of the exporter switch:** the OTLP exporter is turned on by the general endpoint and by each per-signal endpoint, and stays off without them.
- **Config validation in `ci.yml`** (new steps next to the existing compose validation):
  - `promtool check config deploy/observability/prometheus.yml`
  - `tempo` / `loki` `-config.verify` (or a dry start)
  - JSON lint of the dashboards and a check that every dashboard has a stable `uid`
  - `docker compose config` with the new required variables set to dummies
- **Smoke test (manual, then in `deploy.yml`):** after deployment, `GET <GRAFANA_URL>/api/health` returns `ok`, and a Prometheus query for `up{service_name="guesswho-backend"}` returns data. This can run through Grafana's API with a service-account token stored as a secret.

## 5. Security and privacy checklist

- Only Grafana is reachable from outside. Prometheus, Tempo and Loki publish no ports and have no domain.
- Grafana: strong admin password from `.env`, no sign-up, no anonymous access, HTTPS through Coolify, `GF_SECURITY_COOKIE_SECURE=true`.
- No secrets in telemetry: check that the LLM and S3 HTTP spans carry no `Authorization` headers or API keys in URLs (the default HttpClient instrumentation records no headers; keep it that way).
- No puzzle spoilers or question text in metrics, traces or logs (`EnableSensitiveData=false`; review log messages that include the person's name).
- 7-day retention on every store, so personal data in logs (IPs, usernames) is gone after a week.
- Pinned image versions. Renovate/Dependabot can bump them like the other dependencies.

## 6. Acceptance criteria (phase 1)

1. After `docker compose -f deploy/docker-compose.yml up -d`, Grafana is reachable (on Coolify, at its domain), asks for a login, and offers no sign-up.
2. The **Guess Who** folder holds the "Service overview" dashboard, with live request rate, error rate, latency, runtime, outgoing-HTTP and database panels for `guesswho-backend`.
3. Clicking an exemplar on a latency panel opens the trace in Tempo. The trace shows the HTTP request, its database calls and (for questions) the LLM call with token usage.
4. From a trace, "Logs for this span" opens the matching Loki logs.
5. The Tempo service graph shows backend → Postgres, S3, Wikipedia and the LLM provider.
6. After a restart, dashboards, data sources and data are still there (volumes plus provisioning).
7. The README explains how to reach Grafana and how to add a dashboard.

## 7. Decisions

| Question | Decision |
|---|---|
| Self-hosted or Grafana Cloud | Self-hosted, in the existing compose file |
| Grafana access | Own subdomain, Grafana's own admin login |
| Alerts | None |
| Retention | 7 days for metrics, traces and logs |
| Logs | Included (Loki) |
| Number of services | Four: Prometheus, Tempo, Loki, Grafana (no collector; see "Why not fewer services?") |
