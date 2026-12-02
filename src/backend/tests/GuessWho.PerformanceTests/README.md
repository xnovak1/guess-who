# Answer engine performance test

Evaluates one answer-engine configuration (provider + model + settings) on the **knowledge summary** of Marie
Curie's Wikipedia article: the compact JSON fact sheet the game sends, never the full article. Every question goes
through the app's own engine and `AnswerVerifier`, exactly as in `GameService`, so the results are what players
would see.

It calls a paid API, so it is **opt-in** and meant to run locally. In CI (and in a normal `dotnet test`) it is
skipped because `Performance:Enabled` is not set.

## What it measures

`Data/marie-curie.questions.json` holds 83 questions with the expected answer and, where the article leaves room,
other acceptable answers. They are grouped into categories: facts (yes / no), inferences (dates, "alive today"),
negations, unknown/subjective, open (non yes/no) questions, guesses of other people, correct guesses of the
person and prompt injections.

Per run:

| Metric | Meaning |
|---|---|
| Strict accuracy | Share of questions answered with the expected answer |
| Lenient accuracy | Expected **or** acceptable answer |
| Harmful answers | A wrong **yes/no/correct**: misleads the player or solves the game for them. "I don't know" is never harmful. Watch this one most |
| Engine failures | Errors and timeouts (the game shows "I don't know") |
| "I don't know" rate | Too high = unhelpful model |
| Latency | Mean, p50, p95, max per question (wall clock, including the network) |
| Tokens | Input (and the cached share), output and reasoning tokens per question |
| Cost | As reported by OpenRouter for each call, total and per 1,000 questions |

The verifier rules that fired and the upstream provider that OpenRouter routed to are listed too.

## Run it

1. Copy `perfsettings.example.json` to `perfsettings.local.json` (git-ignored) in this folder and fill in the
   OpenRouter key and the models of the answer engine and the summarizer. Environment variables override the file, so you can switch the model per run
   without editing it.
2. Run:

   ```bash
   dotnet test --project src/backend/tests/GuessWho.PerformanceTests
   ```

   or with environment variables only:

   ```bash
   Performance__Enabled=true \
   AnswerEngine__Provider=OpenRouter \
   AnswerEngine__Model=google/gemini-2.5-flash-lite \
   AnswerEngine__ApiKey=sk-or-... \
   Catalog__Summarizer__Provider=OpenRouter \
   Catalog__Summarizer__Model=google/gemini-2.5-flash \
   Catalog__Summarizer__ApiKey=sk-or-... \
   Catalog__Summarizer__ReasoningEffort=Low \
   dotnet test --project src/backend/tests/GuessWho.PerformanceTests
   ```

   PowerShell: `$env:AnswerEngine__Model = "openai/gpt-5.4-nano"` and so on, then the same `dotnet test`.

The first run downloads the article with the app's Wikipedia importer and saves it as
`Data/knowledge/en.Marie_Curie.rev<revision>.txt`. It then summarizes it with the app's summarizer and template and
saves the result as `Data/knowledge/en.Marie_Curie.rev<revision>.<summarizer-model>.<template-hash>.summary.json`.
Later runs reuse both, so every answer-engine model sees the same summary; summarizing costs only once. Changing the
summarizer model or editing the template creates a new summary file. Commit the files to share the exact text, or
delete them to test a newer revision or redo the summary.

## Troubleshooting

**`knowledge_summary.truncated`**: the summarizer hit `Catalog:Summarizer:MaxOutputTokens` before finishing. The
message says how many tokens it generated and how many of them were reasoning. Thinking models (Gemini 2.5 Flash,
GPT-5 family) count their reasoning against the same limit, and a long article can use most of it. Set
`Catalog:Summarizer:ReasoningEffort` to `Low` (summarizing is extraction, it needs little thinking) or raise
`MaxOutputTokens` (default 16384; only generated tokens are billed). If the reasoning count is small but the output
still hits the limit, the model got stuck repeating itself: try another summarizer model.

## Settings

| Setting | Meaning |
|---|---|
| `Performance:Enabled` | Must be `true`, otherwise the test is skipped |
| `Performance:Repeat` | Ask every question this many times in one run (default 1) |
| `Performance:Label` | Free text stored with the results, e.g. `reasoning-low` |
| `Performance:OutputDirectory` | Defaults to `perf-results/` at the repository root (git-ignored) |
| `AnswerEngine:*` | Same as the app: `Provider`, `Model`, `ApiKey`, `Endpoint`, `ReasoningEffort`, `UseJsonSchema`, `Temperature`, `MaxOutputTokens`, `TimeoutSeconds` |
| `Catalog:Summarizer:*` | Same as the app: `Provider`, `Model`, `ApiKey`, `Endpoint`, `ReasoningEffort`, `UseJsonMode`, `MaxOutputTokens`, `TimeoutSeconds`, `TemplatePath`. Required for a real answer engine |

`AnswerEngine:Provider=Fake` with the default `Catalog:Summarizer:Provider=Fake` runs the harness for free (keyword
matching, no API) to check the setup. A real answer engine with the fake summarizer is refused, because the fake
"summary" is just the start of the article.

## Models to compare

Through OpenRouter (check the exact ids at https://openrouter.ai/models):

| Provider | Model | Notes |
|---|---|---|
| `OpenRouter` | `google/gemini-2.5-flash-lite` | Cheapest Gemini, implicit prompt caching |
| `OpenRouter` | `openai/gpt-5.4-nano` | Reasoning model: try `ReasoningEffort` `Low` / `None` |
| `OpenRouter` | `deepseek/...` (V4 Flash) | Very cheap cached input; set `UseJsonSchema=false` if it rejects the schema |
| `OpenRouter` | `anthropic/claude-haiku-4.5` | Quality reference; no prompt caching through this app |
| `Jev` | `typesafe/jev-1.13` | Decision model via OpenRouter's Decisions API; state is limited to about 32k tokens (summaries fit easily) |

## Results

Each run writes to `perf-results/`:

- `<time>_<model>.md`: readable report with the summary, a per-category table, every question that did not get
  the expected answer (with the raw model output) and provider errors.
- `<time>_<model>.json`: everything, per question (answer, rule, raw output, latency, tokens, cost, upstream
  provider), for your own analysis. Jev's raw output includes its probabilities, so you can try a confidence
  threshold offline.
- `summary.csv`: one line per run. Open it in a spreadsheet and average the runs of each model.

Models are not deterministic, so run each configuration a few times (or set `Performance:Repeat`) before
comparing. Prompt caching makes later questions in a run cheaper and faster, so compare whole runs, not
single questions.

# Storage latency benchmark (S3 vs PostgreSQL)

`StorageLatencyBenchmarkTests` measures how long the catalog's object storage takes to **write**, **read** (the
whole body) and **delete** an object, in the S3 bucket the app used to use and in PostgreSQL, where it keeps them
now. Both sides go through the app's own `IObjectStore` implementations (`S3ObjectStore` and `PostgresObjectStore`),
so the numbers include the same SDK, driver and connection pooling the app uses.

It talks to a real bucket and database, so it is **opt-in** (`StorageBenchmark:Enabled`) and skipped in CI.

## What it measures

Three payloads that match the catalog's objects (override them with `StorageBenchmark:Payloads`):

| Payload | Size | Content |
|---|---|---|
| summary (JSON) | 6 KiB | prose-like text (compresses, like the real summaries) |
| article (text) | 150 KiB | prose-like text |
| photo (JPEG) | 250 KiB | random bytes (does not compress, like a real photo) |

For each payload it runs `Warmup` rounds (default 10, not measured) and then `Iterations` rounds (default 100). Each
round writes, reads and deletes one object in **both** stores; the store that goes first alternates every round, so
network noise hits both alike. The report shows mean, p50, p95, p99 and max per store, payload and operation, the
p50 ratio S3/PostgreSQL, and the latency of the very first call (cold connection, TLS handshake).

It only touches:

- keys under `benchmark/{runId}/` in the bucket, each deleted right after it is read;
- a table `benchmark.stored_objects` (same shape as `catalog.stored_objects`, without the link to a person), which
  it creates and drops again. The app's own tables are never read or written.

Results go to `perf-results/storage-<timestamp>.md` and `.json` (git-ignored).

## Run it

Put the settings in `perfsettings.local.json` (see the `StorageBenchmark` section of `perfsettings.example.json`)
or pass them as environment variables:

```bash
StorageBenchmark__Enabled=true \
StorageBenchmark__Label="from the production host" \
StorageBenchmark__S3__ServiceUrl=https://s3.eu-central-1.amazonaws.com \
StorageBenchmark__S3__Region=eu-central-1 \
StorageBenchmark__S3__BucketName=guesswho \
StorageBenchmark__S3__AccessKey=... \
StorageBenchmark__S3__SecretKey=... \
StorageBenchmark__Postgres="Host=...;Port=5432;Database=guesswho;Username=guesswho;Password=..." \
dotnet test --project src/backend/tests/GuessWho.PerformanceTests -- --filter-class "*StorageLatencyBenchmarkTests"
```

The S3 user needs `s3:PutObject`, `s3:GetObject` and `s3:DeleteObject` on the bucket; the database user needs to
create a schema (or run it against a scratch database).

## Where to run it

Latency depends mostly on where the benchmark runs. What matters for the game is the path **from the backend**: the
backend talks to PostgreSQL over the compose network on the same host, and to S3 over the internet. So run the
benchmark on the production host, where it sees the same network as the backend. In the deployment the database
has no published port and sits on an internal network without internet access, so start an SDK container attached
to both compose networks (with Coolify, the network names differ; see `docker network ls`):

```bash
docker create --name storage-benchmark -it -v "$PWD":/src -w /src \
  --env-file benchmark.env --network guess-who_default mcr.microsoft.com/dotnet/sdk:10.0 \
  dotnet test --project src/backend/tests/GuessWho.PerformanceTests -- --filter-class "*StorageLatencyBenchmarkTests"
docker network connect guess-who_data storage-benchmark
docker start -ai storage-benchmark && docker rm storage-benchmark
```

with the `StorageBenchmark__*` settings in `benchmark.env` and `Host=db` in the connection string. Running it on
your own machine works too, but then both numbers include your internet connection, which hides most of the
difference.

Keep in mind that players rarely cause a storage read: `CatalogCache` keeps the day's summary and photo in memory, so
the storage is read once per person and day (and per admin change). The latency matters most for admin actions
(import, re-summarize, photo upload) and the first request after a restart or a new day.
