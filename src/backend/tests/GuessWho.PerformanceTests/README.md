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
