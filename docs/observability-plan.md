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

```
                         ┌──────────────────────── docker compose (deploy/) ────────────────────────┐
 browser ──► frontend ──►│ backend ──OTLP──► otel-collector ──┬─► Prometheus  (metrics, exemplars) │
   (nginx)               │                                    ├─► Tempo       (traces)  ─┐         │
                         │                                    └─► Loki        (logs)     │         │
                         │                                                    span metrics +       │
                         │                                                    service graph ───► Prometheus
 admin ──HTTPS (Coolify)─┼──► grafana ──queries──► Prometheus / Tempo / Loki                      │
                         └───────────────────────────────────────────────────────────────────────────┘
```

- **OpenTelemetry Collector (contrib)** is the single OTLP endpoint for the backend. The backend stays vendor-neutral, and the backends behind the collector can be swapped (for example to Grafana Cloud) by changing collector config only. The collector also batches, filters, applies memory limits and samples.
- **Prometheus 3** stores metrics. It ingests OTLP natively (`--web.enable-otlp-receiver`), keeps exemplars (`--enable-feature=exemplar-storage`) so latency panels link to traces, and accepts remote-write from Tempo's metrics generator.
- **Grafana Tempo** stores traces. Its metrics generator produces span metrics and a **service graph** (backend → Postgres, S3, Wikipedia, LLM provider).
- **Grafana Loki** stores logs. These are not strictly asked for, but the backend already exports them over OTLP. Logs carry `trace_id`, so with Loki you can jump trace → logs and logs → trace. This is cheap to add and very useful when debugging.
- **Grafana** gets its data sources and dashboards from files in the repository, so they are reviewed in pull requests and reproduced on every deployment.

### Decision: self-hosted vs. Grafana Cloud

| | Self-hosted in compose (**recommended**) | Grafana Cloud free tier |
|---|---|---|
| Infra | 5 more containers, roughly 1–1.5 GB RAM, disk for retention | None. The collector exports to Cloud over OTLP. |
| Data | Stays on our host (player IPs, usernames in logs) | Sent to a third party |
| Limits | Whatever the host can hold | About 10k metric series, 50 GB traces/logs, 14-day retention |
| Same setup locally | Yes | Needs an account and key |

We recommend self-hosting. It matches the current deployment model (everything in one compose file under Coolify) and keeps the data in house. Because the collector sits in between, switching to Grafana Cloud later means changing **only** `otel-collector.yaml` and `.env`. No application change is needed.

### Decision: how admins reach Grafana

1. **Phase 1 (recommended): its own subdomain through Coolify** (for example `grafana.<domain>`). Grafana has its own admin login, sign-up and anonymous access are off, and the password is `GRAFANA_ADMIN_PASSWORD` in `.env`. This is simple and robust.
2. **Later (optional): reuse the app's Admin login.** Serve Grafana under `/grafana/` from the existing nginx. Gate it with `auth_request` to a new backend endpoint (for example `GET /api/auth/admin-check`, which returns 204 for the `Admin` role and 401/403 otherwise), and turn on Grafana's `auth.proxy` with the username header. Admins then sign in once. This needs care: header spoofing, cookie paths, and the CSP for Grafana's assets.

**Networking constraint (from `docker-compose.yml`).** A service that Coolify's Traefik routes to must be on **exactly one** network, or Traefik intermittently returns 504 errors. So `grafana` gets no `networks:` key, just like `frontend`. The collector, Prometheus, Tempo and Loki publish **no ports** and get no Coolify domain. Only Grafana is reachable from outside.

## 3. Work breakdown

The work is split into phases. Each phase ends in a pull request that can be shipped on its own, and **phase 1 already fulfils the user story.**

### Phase 1: Telemetry pipeline and a first dashboard (MVP)

**Deployment (`deploy/`)**

- New services in `deploy/docker-compose.yml`, with image versions pinned (no `latest`), `restart: unless-stopped`, memory limits and named volumes:
  - `otel-collector` (`otel/opentelemetry-collector-contrib`): an OTLP receiver on gRPC 4317 and HTTP 4318, reachable only inside compose. Processors: `memory_limiter`, `batch`, `resource` (adds `deployment.environment`), and a `filter` that drops health-check spans. Exporters: `otlphttp/prometheus` (Prometheus' `/api/v1/otlp`), `otlp/tempo`, and `otlphttp/loki` (Loki's native OTLP endpoint).
  - `prometheus`: OTLP receiver, exemplar storage, remote-write receiver, `--storage.tsdb.retention.time=${METRICS_RETENTION:-30d}`. Set `otlp.promote_resource_attributes` (`service.name`, `service.instance.id`, `deployment.environment`) so they become labels.
  - `tempo`: local storage, block retention `${TRACES_RETENTION:-168h}`, metrics generator (`service-graphs`, `span-metrics`) remote-writing to Prometheus.
  - `loki`: single-binary, filesystem storage, retention `${LOGS_RETENTION:-336h}`, OTLP ingestion.
  - `grafana`: `GF_SECURITY_ADMIN_PASSWORD=${GRAFANA_ADMIN_PASSWORD:?…}`, `GF_USERS_ALLOW_SIGN_UP=false`, `GF_AUTH_ANONYMOUS_ENABLED=false`, `GF_SERVER_ROOT_URL=${GRAFANA_URL}`, and port 3000 not published (`GRAFANA_BIND`/`GRAFANA_PORT` behave like `HTTP_BIND`/`HTTP_PORT` for non-Coolify hosts).
- The backend's environment gets `OTEL_EXPORTER_OTLP_ENDPOINT=http://otel-collector:4317`, `OTEL_SERVICE_NAME=guesswho-backend` and `OTEL_RESOURCE_ATTRIBUTES=deployment.environment=${DEPLOY_ENVIRONMENT:-production}`.
- Config files go in a new folder, `deploy/observability/`:
  ```
  deploy/observability/
    otel-collector.yaml
    prometheus.yml
    tempo.yaml
    loki.yaml
    grafana/provisioning/datasources/datasources.yaml   # Prometheus, Tempo, Loki, cross-linked
    grafana/provisioning/dashboards/dashboards.yaml     # file provider → folder "Guess Who"
    grafana/dashboards/*.json
  ```
- Data sources are linked to each other: Prometheus exemplars → Tempo (`trace_id`), Tempo → Loki (trace to logs, by `trace_id`) and Tempo → Prometheus (span metrics, service graph), Loki derived field `trace_id` → Tempo.
- `deploy/.env.example`: add `GRAFANA_ADMIN_PASSWORD`, `GRAFANA_URL`, the retention settings and `DEPLOY_ENVIRONMENT`, each with comments in the style of the existing ones.

**Backend (`src/aspire/GuessWho.ServiceDefaults/Extensions.cs`)**

- Add `.AddSource("Npgsql")` and `.AddMeter("Npgsql")` to collect database spans and pool/command metrics. Using names instead of the `Npgsql.OpenTelemetry` package keeps ServiceDefaults free of a Npgsql dependency. Check that the architecture tests still pass.
- Add the built-in ASP.NET Core / .NET meters that the instrumentation package does not register by itself: `Microsoft.AspNetCore.RateLimiting` (rejections of the question/auth limiters), `Microsoft.AspNetCore.Identity` (sign-ins, lockouts; new in .NET 10), `Microsoft.AspNetCore.Diagnostics` (unhandled exceptions), `Microsoft.EntityFrameworkCore`.
- Turn on trace-based exemplars (`metrics.SetExemplarFilter(ExemplarFilterType.TraceBased)`).
- Make sure `service.name` falls back to `guesswho-backend` when `OTEL_SERVICE_NAME` is missing (`ConfigureResource(r => r.AddService(...))`), so no data shows up as `unknown_service`.
- Keep `EnableSensitiveData` **off** on the LLM telemetry. Question text, prompts and the day's person must not end up in traces, because they would spoil the puzzle for anyone with Grafana access and could hold personal data.

**First dashboard: "Guess Who · Service overview"**

- Request rate, error rate (5xx and 4xx separately) and p50/p95/p99 latency, per route (`http.route`), from `http_server_request_duration_seconds`, with exemplars.
- Active requests, rate-limiter rejections, unhandled exceptions.
- Runtime: CPU, working set, GC heap and collections, thread-pool queue length.
- Outgoing HTTP by host (Wikipedia, S3, LLM provider): rate, errors, latency.
- Database: Npgsql command duration and rate, connection pool use.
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

### Phase 3: Alerts and infrastructure metrics

- Grafana alert rules provisioned from `deploy/observability/grafana/provisioning/alerting/`:
  - backend down / no telemetry for 5 minutes;
  - 5xx rate > 5% for 10 minutes;
  - p95 latency of `POST /api/game/today/questions` > 5 s for 10 minutes;
  - answer-engine fallback rate > 20% for 10 minutes (the LLM is failing, so players get "I don't know");
  - summary failures, or fewer than N playable people;
  - Prometheus/Tempo/Loki volume more than 80% full.
- A contact point (email, Discord or Slack webhook; see the open questions), with its secret in `.env`.
- **PostgreSQL metrics:** the collector's `postgresql` receiver, using a read-only monitoring role. The collector then needs access to the internal `data` network. That is fine, because it publishes no ports.
- **nginx metrics:** `stub_status` on an internal-only location, plus the collector's `nginx` receiver. This shows request and connection counts at the edge, including requests that never reach the backend.
- **Container metrics** (optional): the collector's `docker_stats` receiver, so containers' CPU/memory sit next to the app metrics.

### Phase 4: Optional improvements

- **Single sign-on** with the app's Admin role (see section 2), plus a "Monitoring" link in the admin dashboard's tab bar pointing at the configured Grafana URL. This is a frontend change, so its pull request needs screenshots (desktop + 390 px), as `CLAUDE.md` requires.
- **Local Grafana under Aspire:** an opt-in AppHost switch (`Observability:Grafana=true`) that adds the collector and `grafana/otel-lgtm` as containers and fans the backend's OTLP out to both the Aspire dashboard and Grafana. Dashboards can then be built and tested locally against real data.
- **Frontend real-user monitoring** (Grafana Faro): web vitals, JS errors, front-to-back traces. This needs CSP changes in `deploy/nginx` and a collector endpoint reachable from browsers. Weigh it against privacy before starting.
- **Tail sampling** in the collector (keep all errors and slow traces, sample the rest) once traffic makes trace storage noticeable. At today's volume, keep 100%.

## 4. Testing and CI

- **Unit tests** (test-first): every domain metric is recorded with the right value and tags (`MetricCollector<T>`), and no forbidden tags appear.
- **Integration test:** with an in-memory OTel exporter on the `WebApplicationFactory`, asking a question produces the expected span tree (HTTP → game span → `gen_ai` span) and the `guesswho.game.questions` metric.
- **Config validation in `ci.yml`** (new steps next to the existing compose validation):
  - `otelcol-contrib validate --config deploy/observability/otel-collector.yaml`
  - `promtool check config deploy/observability/prometheus.yml`
  - `tempo` / `loki` `-config.verify` (or a dry start)
  - JSON lint of the dashboards and a check that every dashboard has a stable `uid`
  - `docker compose config` with the new required variables set to dummies
- **Smoke test (manual, then in `deploy.yml`):** after deployment, `GET <GRAFANA_URL>/api/health` returns `ok`, and a Prometheus query for `up{service_name="guesswho-backend"}` returns data. This can run through Grafana's API with a service-account token stored as a secret.

## 5. Security and privacy checklist

- Only Grafana is reachable from outside. The collector, Prometheus, Tempo and Loki publish no ports.
- Grafana: strong admin password from `.env`, no sign-up, no anonymous access, HTTPS through Coolify, `GF_SECURITY_COOKIE_SECURE=true`.
- No secrets in telemetry: check that the LLM and S3 HTTP spans carry no `Authorization` headers or API keys in URLs (the default HttpClient instrumentation records no headers; keep it that way).
- No puzzle spoilers or question text in metrics, traces or logs (`EnableSensitiveData=false`; review log messages that include the person's name).
- Retention limits on every store (see `.env`), so personal data in logs (IPs, usernames) does not pile up forever.
- Pinned image versions. Renovate/Dependabot can bump them like the other dependencies.

## 6. Acceptance criteria (phase 1)

1. After `docker compose -f deploy/docker-compose.yml up -d`, Grafana is reachable (on Coolify, at its domain), asks for a login, and offers no sign-up.
2. The **Guess Who** folder holds the "Service overview" dashboard, with live request rate, error rate, latency, runtime, outgoing-HTTP and database panels for `guesswho-backend`.
3. Clicking an exemplar on a latency panel opens the trace in Tempo. The trace shows the HTTP request, its database calls and (for questions) the LLM call with token usage.
4. From a trace, "Logs for this span" opens the matching Loki logs.
5. The Tempo service graph shows backend → Postgres, S3, Wikipedia and the LLM provider.
6. After a restart, dashboards, data sources and data are still there (volumes plus provisioning).
7. The README explains how to reach Grafana and how to add a dashboard.

## 7. Open questions

1. **Self-hosted or Grafana Cloud?** The plan assumes self-hosted. How much RAM and disk does the production host have to spare? The stack needs about 1–1.5 GB RAM plus disk for retention.
2. **Grafana access:** a separate subdomain with Grafana's own login for now (recommended), or the app's Admin login from the start?
3. **Alerts:** which channel (email, Discord, Slack, …), and who receives them?
4. **Retention:** are 30 days of metrics, 7 days of traces and 14 days of logs right?
5. **Logs:** include Loki in phase 1 (recommended, since logs are already exported), or limit it strictly to metrics and traces?
