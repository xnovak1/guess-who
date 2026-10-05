# Observability with Grafana: Plan

**User story.** As an admin, I want a Grafana dashboard where I can monitor the metrics and traces of Guess Who, so that I can see how the system behaves in production and find the cause when it misbehaves.

## 1. Where we were before phase 1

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

Decided: **self-hosted**, Grafana on **its own subdomain with Grafana's own login**, **no alerts**, **7 days of retention for everything**, **logs included**, **with an OpenTelemetry Collector**.

```
                       ┌─────────────────────── docker compose (deploy/) ───────────────────────┐
 browser ──► frontend ─┼─► backend ──OTLP──► otel-collector ──┬─► Prometheus  (metrics) ◄─┐       │
   (nginx)             │                                      ├─► Tempo       (traces) ───┘ span  │
                       │                                      └─► Loki        (logs)    metrics,  │
                       │                                                                service   │
 admin ──HTTPS (Coolify)─► grafana ──queries──► Prometheus / Tempo / Loki               graph     │
                       └─────────────────────────────────────────────────────────────────────────┘
```

That makes **five new services**:

- The **OpenTelemetry Collector** is the backend's single OTLP endpoint. It batches the data, protects itself with a memory limit, adds `deployment.environment`, and forwards each signal to its store. Its own health shows up in Prometheus. A later Postgres/nginx receiver or sampling only needs collector config.
- **Prometheus 3** stores metrics. It takes OTLP natively, keeps exemplars (so latency panels link to traces) and accepts remote-write from Tempo.
- **Grafana Tempo** stores traces. Its metrics generator produces span metrics and the **service graph**.
- **Grafana Loki** stores logs, with their `trace_id`, so you can jump trace → logs and logs → trace.
- **Grafana** gets its data sources and dashboards from files in the repository.

### Why not fewer services?

Metrics, traces and logs need different storage and query languages (PromQL, TraceQL, LogQL), so there is one store each.

| Option | Services | Verdict |
|---|---|---|
| **Separate stores + OpenTelemetry Collector (chosen)** | 5 | |
| Separate stores, no collector | 4 | Works, because all three stores take OTLP. The collector was kept as one stable endpoint for the app and a place for future processing. |
| `grafana/otel-lgtm` (all in one image) | 1 | Grafana describes it as an image for development, demos and testing. It turns on anonymous admin access by default, and its retention is harder to control. A good fit for **local development** (phase 4) only. |
| One general-purpose store (ClickHouse, OpenObserve) | 2–3 | No PromQL. Loses Grafana's ready-made correlations. |

Memory limits: collector 256 MB; Prometheus, Tempo and Loki 512 MB each; Grafana 768 MB. In the local test with steady traffic, the five used about 0.8 GB together: Grafana 365 MB, Tempo 255 MB, Loki 86 MB, collector 52 MB, Prometheus 46 MB.

### Grafana access

Grafana gets its own subdomain through Coolify (for example `grafana.<domain>`). It has its own admin login, sign-up and anonymous access are off, and the password is `GRAFANA_ADMIN_PASSWORD` in `.env`.

**Networking constraint (from `docker-compose.yml`).** A service that Coolify's Traefik routes to must be on **exactly one** network, or Traefik intermittently returns 504 errors. So `grafana` gets no `networks:` key, just like `frontend`. The collector and the stores also stay on `default`; none of them publishes a port or has a domain.

## 3. Work breakdown

The work is split into phases. Each phase ends in a pull request that can be shipped on its own, and **phase 1 already fulfils the user story.**

### Phase 1: Telemetry pipeline and a first dashboard (done)

Implemented on branch `docs/grafana-observability-plan`.

**Deployment**

- `deploy/docker-compose.yml` has five new services. Each has a memory limit and `restart: unless-stopped`; the stores and Grafana also have a named volume.
- **Configuration is baked into the images.** [`deploy/observability.Dockerfile`](../deploy/observability.Dockerfile) has one stage per service, and pins the versions: collector-contrib 0.162.0, Prometheus 3.15.0, Tempo 3.0.0, Loki 3.7.8, Grafana 13.2.3. Bind mounts would come up empty where compose runs outside the repository checkout (Coolify).
- Config files in [`deploy/observability/`](../deploy/observability):
  - `otel-collector.yaml`: an OTLP receiver; the processors `memory_limiter`, `resource` and `batch`; one exporter per store.
  - `prometheus.yml`: promotes `deployment.environment`, and the meter name as `otel_scope_name`, to labels. It also scrapes the collector's own metrics.
  - `tempo.yaml`: 168h retention. Tempo 3 has no compactor any more, so retention is set under `backend_scheduler`/`backend_worker`. The service graph names the backend's dependencies by `db.system.name` and `server.address`.
  - `loki.yaml`: 168h retention through the compactor.
  - `grafana/provisioning`: the data sources, cross-linked (exemplars → Tempo, Tempo ↔ Loki by `trace_id`, Tempo → Prometheus for the service graph), and the dashboard provider.
- The backend gets these settings:
  - `OTEL_EXPORTER_OTLP_ENDPOINT=http://otel-collector:4317`
  - `OTEL_SERVICE_NAME=guesswho-backend`
  - `OTEL_METRIC_EXPORT_INTERVAL=15000`. The default is 60 s, which is too coarse for Grafana's rate windows.
- New settings in `.env.example`: `GRAFANA_ADMIN_USER`, `GRAFANA_ADMIN_PASSWORD` (required), `GRAFANA_URL`, `GRAFANA_COOKIE_SECURE`, `GRAFANA_BIND`, `GRAFANA_PORT` and `DEPLOY_ENVIRONMENT`.

**Backend** (`GuessWho.ServiceDefaults/Extensions.cs`, covered by `TelemetryTests` in the integration tests)

- Npgsql spans and metrics are collected (by name, so ServiceDefaults has no Npgsql dependency).
- New meters: `Microsoft.AspNetCore.RateLimiting`, `…Identity`, `…Diagnostics` and `Microsoft.EntityFrameworkCore`.
- Exemplars are trace-based.
- `service.name` falls back to `guesswho-backend` when `OTEL_SERVICE_NAME` is not set.
- The LLM telemetry still runs without sensitive data. A local check found no question texts in traces or logs.

**Dashboard "Guess Who · Service overview"** (`grafana/dashboards/service-overview.json`) has these rows:

- **Overview:** key numbers.
- **HTTP API:** rate by route and status, latency with exemplars, rate limiter, sign-ins and registrations.
- **LLM:** calls, p95 latency, errors and tokens, for the answer engine and the summarizer separately.
- **Dependencies:** outgoing HTTP by host, database operations, latency and connections, EF Core.
- **Traces and logs:** service graph, slow or failed requests, warnings and errors.
- **Runtime:** CPU, memory, GC and thread pool.
- **Telemetry pipeline:** collector sent/failed/refused (collapsed).

**CI:** [`deploy/observability/validate.sh`](../deploy/observability/validate.sh) runs in the `Docker images` job. It builds each stage and runs the service's own validator on the baked config. It also starts Grafana and checks that every dashboard and data source provisions.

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
- Instead of separate exporters, the collector's `postgresql`, `nginx` and `docker_stats` receivers can do all of this. That needs collector config only, plus the `data` network for PostgreSQL.

### Phase 4: Optional improvements

- A **"Monitoring" link** in the admin dashboard's tab bar, pointing at the configured Grafana URL. This is a frontend change, so its pull request needs screenshots (desktop + 390 px), as `CLAUDE.md` requires.
- **Local Grafana under Aspire:** an opt-in AppHost switch (`Observability:Grafana=true`) that adds the all-in-one `grafana/otel-lgtm` container (fine for development) and points the backend's OTLP at it instead of the Aspire dashboard. Dashboards can then be built and tested locally against real data.
- **Frontend real-user monitoring** (Grafana Faro): web vitals, JS errors, front-to-back traces. This needs CSP changes in `deploy/nginx` and an endpoint reachable from browsers (Grafana Alloy or a collector). Weigh it against privacy before starting.
- **Sampling** once traffic makes trace storage noticeable: head sampling in the SDK (`OTEL_TRACES_SAMPLER=parentbased_traceidratio`), or tail sampling in the collector to keep all errors and slow traces. At today's volume, keep 100%.

## 4. Testing and CI

- **Unit tests** (test-first): every domain metric is recorded with the right value and tags (`MetricCollector<T>`), and no forbidden tags appear.
- **Integration test:** with an in-memory OTel exporter on the `WebApplicationFactory`, asking a question produces the expected span tree (HTTP → game span → `gen_ai` span) and the `guesswho.game.questions` metric.
- **Config validation in `ci.yml`** (done in phase 1): `deploy/observability/validate.sh` and `docker compose config` with the new required variables.
- **Telemetry integration test** (done in phase 1): `TelemetryTests` checks that database calls are traced and measured and that the service is named.
- **Smoke test (manual, then in `deploy.yml`):** after deployment, `GET <GRAFANA_URL>/api/health` returns `ok`, and a Prometheus query for `up{service_name="guesswho-backend"}` returns data. This can run through Grafana's API with a service-account token stored as a secret.

## 5. Security and privacy checklist

- Only Grafana is reachable from outside. The collector, Prometheus, Tempo and Loki publish no ports and have no domain.
- Grafana: strong admin password from `.env`, no sign-up, no anonymous access, HTTPS through Coolify, `GRAFANA_COOKIE_SECURE=true` behind HTTPS, and no calls home (update checks and usage reporting off).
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
| Number of services | Five: OpenTelemetry Collector, Prometheus, Tempo, Loki, Grafana (see "Why not fewer services?") |
