# Security audit report: guess-who

## 1. Run scope and limits

| | |
|---|---|
| Tool | `security-audit` skill (cloudflare/security-audit-skill @ `c1c8a8c`), full audit mode |
| Profile | `standard`, unscoped. Covers `src/`, `deploy/`, `.github/`, root build files. Excludes `.claude/` (audit tooling). |
| Source ref | `ef3f788` on `chore/add-security-audit-skill`. The application code is identical to `main` @ `b6f95d3`, and the worktree was clean. |
| Budget | 32 agent invocations, 29 spent: 4 reconnaissance, 8 hunters (7 in wave 1, 1 in wave 2), 3 coverage critics (2 post-wave, 1 final-clean), 7 Phase 3 candidate verifiers, 7 Phase 5 record verifiers. |
| Execution | **Source-only.** The environment has no OS-enforced sandbox, no .NET SDK, no NuGet cache, and no frontend `node_modules` (the installed Node 22 is below the required 24). No target code, build or test was run, and nothing was sent to any deployed endpoint. |
| Prior runs | None. This is the first ledger for this repository. |
| Deferred / out of scope | None deferred. `.claude/` is out of scope. |

**What this means for the verdicts:** the skill only marks a finding `confirmed` when a bounded local reproduction exists. Because nothing could be run, every surviving lead is `needs_validation`, and none carries a severity. Each lead comes with a concrete xUnit/WebApplicationFactory test that would settle it.

## 2. Security posture summary

The codebase is in good shape on the classic web basics, all verified at source level:
- every unsafe `/api` method is covered by double-submit antiforgery;
- all admin routes are gated at the route-group level by a role policy;
- game and stats lookups are owner-scoped and take no client-supplied ids;
- the frontend has no HTML-injection sinks;
- SQL is parameterised;
- CI does not expose secrets to PR code.

The open leads cluster in four areas:
- **trust decisions delegated to the LLM**: the model's `correct` verdict, and an unvalidated summary that is built from Wikipedia text and fed into the answer prompt;
- **quota scoping**: rate limits keyed on an IP that the proxy chain may collapse, and a per-player cap keyed on a cookie the client can drop;
- **admin bootstrap by username match**;
- **session lifecycle**: no server-side revocation, and an unthrottled password check on change-password.

## 3. Confirmed findings

None. See section 1 for why a source-only run cannot produce confirmed records.

## 4. Confirmed finding details

Not applicable.

## 5. NEEDS VALIDATION

These leads have no severity and are listed in suggested triage order. Full traces, blockers and plans are in [NEEDS-VALIDATION.md](NEEDS-VALIDATION.md).

| # | Lead | Repository trace | Exact blocker | Bounded local next step | Owner-observed check |
|---|---|---|---|---|---|
| NV-1 | Admin bootstrap grants `Admin` to any pre-registered account with the configured username | `AuthEndpoints.cs:46` (open register) → `deploy/docker-compose.yml:50` (`ADMIN_PASSWORD` defaults to empty, so bootstrap is skipped) → `IdentityInitializer.cs:53` `FindByNameAsync` → `:65` `AddToRoleAsync(Admin)` with no password or ownership check | Initializer not executed; whether a deployment ever ran with an empty `ADMIN_PASSWORD` while registration was open | Integration test: register `admin` with no admin password configured, restart with a password set, then log in with the attacker's password and call `/api/catalog/admin/persons` | List Admin-role users with their `CreatedAt`, check for the "Created administrator account" log line, and confirm the configured password actually signs in |
| NV-2 | An LLM `correct` verdict solves the game with no deterministic name match | `GameEndpoints.cs:28` → `LlmAnswerEngine.cs:43` → `GameService.cs:105` → `AnswerVerifier.cs:50` (accepted) → `GameSession.cs:88` Solved, which reveals the name and photo | Verifier not executed; whether the configured model follows an injected "answer correct". The default `Fake` engine is not affected. | `AnswerVerifier.Verify` with output `{"answer":"correct"}` for a question that names no one; `GameService.AskAsync` with a stub engine | 2–3 injection-style questions against a non-production key with a dummy person |
| NV-3 | Behind Coolify/Traefik, every client shares one rate-limit bucket | `deploy/nginx/default.conf:33` (`$proxy_add_x_forwarded_for`) → `docker-compose.yml:40` (`ForwardLimit` = 1) → `Program.cs:74` partition = `RemoteIpAddress` → login/register/questions | Middleware not executed; actual Traefik → nginx topology | WebApplicationFactory test sending two-hop `X-Forwarded-For` headers from different clients; the third request returns 429 | Compare `RemoteIpAddress` / access logs for two client networks |
| NV-4 | Paid LLM budget is scoped to a droppable cookie and an exact IP | `GameEndpoints.cs:28` → `Program.cs:74` → `PlayerIdentity.cs:63` (new id when no cookie) → `GameService.cs:49` (new session) → `LlmAnswerEngine.cs:59` | Not executed; production provider (default `Fake`), edge topology and IPv6 handling, provider spend cap | Counting stub engine: 101 cookie-less questions from one IP, and 31 addresses in one IPv6 /64 | Check the provider setting, the `RemoteIpAddress` seen for two clients, IPv6 at the edge, and the provider spend limit |
| NV-5 | `change-password` checks the current password with no lockout or rate limit | `AuthEndpoints.cs:36` (no `RequireRateLimiting`) → `:131` → `:143` `ChangePasswordAsync` | Not executed; Identity 10.0.12 lockout behaviour inside `ChangePasswordAsync` | 20 wrong-password calls, then assert no 429 and `AccessFailedCount` = 0, and that it still succeeds while locked out | Confirm the Identity package version and any edge rate limit |
| NV-6 | Logout does not revoke `gw_auth`; password change leaves other sessions valid until the next stamp check | `AuthEndpoints.cs:117` (only `SignOutAsync`) → `IdentityModule.cs:61` (default validator) → `:68` (30-day sliding expiry) → `AuthEndpoints.cs:149` | Not executed; default `ValidationInterval` in the pinned framework | Replay a pre-logout cookie against `/api/stats/me`; with a `FakeTimeProvider`, replay at +29 and +31 minutes | None needed |
| NV-7 | Wikipedia article text can plant lasting instructions in the shared answer prompt | `PersonKnowledgeImporter.cs:41` → `LlmKnowledgeSummarizer.cs:31` → `:124` (checks only that the result parses as a JSON object) → `PersonKnowledgeImporter.cs:119` → `GameService.cs:101` → `LlmAnswerEngine.cs:116` `<reference>` | Not executed; whether the summarizer and answer models carry the instruction through and obey it; whether admins review summaries | Stub summarizer output with an extra key and an instruction value, then assert they are rejected or capped and that the prompt marks them untrusted | Run a sandbox model on a local dummy article (never a live Wikipedia edit), and confirm whether summaries are reviewed |

## 6. Hardening notes and positive patterns

None of these is a finding. In each case no reachable cross-boundary result was established.

**Deployment and edge**
- Grafana and the frontend bind to `0.0.0.0` by default, and `GF_SECURITY_COOKIE_SECURE` defaults to `false`. Default both binds to `127.0.0.1`.
- Prometheus (remote-write and OTLP receivers), Loki, Tempo and the OTel collector are unauthenticated on the `default` network shared with the frontend and backend. Move them to their own internal network.
- nginx passes a client-supplied `X-Forwarded-Proto` through. Use `real_ip` / `set_real_ip_from` for the trusted proxy.
- The nginx `/api/` locations carry no `nosniff` or CSP headers, and uploaded or imported image bytes are not checked for magic numbers. Add both.
- `/health` and `/alive` are anonymous. They are safe only while nginx forwards nothing except `/api/`.
- Production compose defaults the answer engine and summarizer to `Fake`, and `Catalog__Seed__Enabled` to `true`. Consider failing closed in Production.

**Wikipedia import**
- The lead-image fetch (`WikipediaClient.cs:94-102`) has no host allowlist and follows redirects by default. Restrict it to `https://upload.wikimedia.org`.
- The image size cap is enforced only when `Content-Length` is present. Use a bounded streaming read, and set `MaxResponseContentBufferSize` for the article JSON.
- Imported images use a 10 MB cap; uploads use 5 MB. Align them.
- The wave-2 hunter found that only Wikimedia infrastructure controls these URLs and response sizes, so no lower-trust principal can reach them.

**Identity and session**
- Cookies use `SameAsRequest` for `Secure`. Prefer `Always` together with the `__Host-` prefix.
- Hard lockout combined with public usernames lets anyone keep any account locked, the admin included.
- Data-protection keys under `/keys` are not encrypted at rest.
- Login returns early for unknown users, which is a timing difference. It has no impact because usernames are already public.
- `gw_pid` is an unsigned GUID in the same keyspace as user ids. Merging or playing under a victim's user id would need that id to leak, and no non-admin response exposes it. Consider signing the cookie or rejecting ids that exist in the user directory.

**Game**
- The `Fake` engine works as a word oracle over the fact sheet.
- Yes/no questions about the letters of the name are possible; this is game design.
- The cache uses its own `clock.Today` read near midnight. This is harmless.

**Supply chain**
- Actions are pinned by major tag, and images by tag rather than digest.
- There is no NuGet `packages.lock.json`.
- `deploy.yml` does not pass `github.sha` to Coolify, so the commit that gets deployed is not bound to the commit CI tested.
- `workflow_dispatch` from a non-main ref can read `COOLIFY_TOKEN` unless the `production` environment restricts its deployment branches. Owners should confirm that.
- Known-CVE status needs an online `dotnet list package --vulnerable` and `npm audit`.

**Positive patterns observed:**
- antiforgery middleware placed before authorization;
- admin authority enforced at the route-group level;
- no client-supplied owner ids anywhere in the game or stats APIs;
- solved-only image reveal;
- server-generated object keys;
- content-type allowlist for images;
- parameterised SQL only;
- no `innerHTML` or `bypassSecurityTrust*` in the SPA;
- CI uses `pull_request`, not `pull_request_target`, with `contents: read`;
- non-root containers and an internal DB network;
- LLM output reduced to a four-value enum, with a name-leak check.

## 7. Coverage summary

| Status | Units |
|---|---|
| covered | 16 |
| candidate (validated → needs_validation) | 7 |
| blocked | 0 |
| deferred | 0 |
| out of scope | 0 (`.claude/` excluded from scope) |

- 23 deterministic units span the seven selected companions, plus the ordinary access-control, business-logic, injection, resource, crypto, feature-abuse, chained, obvious-things and wildcard classes.
- The MEMORY-SAFETY, DESKTOP-MOBILE and PROTOCOLS-RPC companions were excluded: the code is managed only, and there is no native or IPC code and no RPC or broker.
- The wave-1 critic reopened 2 Wikipedia-download units. A fresh wave-2 hunter closed both, with the trust analysis recorded in the ledger.
- The wave-2 critic and a distinct final-clean critic both returned no missing units and no reassignments.
- Both `validate-findings.cjs` and `validate-coverage-ledger.cjs` pass.
- One run does not exhaust the target. A follow-up run with a .NET SDK and a sandbox should execute the NV plans, which would move each lead to `confirmed` or `rejected`.
