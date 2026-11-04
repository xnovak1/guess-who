# Architecture — guess-who (run-1)

## 1. Product, principals, protected resources
A daily "guess the famous person" web game. Players ask yes/no questions and an answer engine replies; everyone gets the same person each day.
- **Anonymous player**: a random v4 GUID in the HttpOnly `gw_pid` cookie (`src/backend/Shared/GuessWho.SharedKernel.Infrastructure/PlayerIdentity.cs`). Can play today's game: `GET /api/game/today`, `POST /api/game/today/questions`, and `GET /api/game/today/image`, which is served only once solved.
- **Registered user** (role `User`): the Identity cookie `gw_auth`, HttpOnly, Lax, SameAsRequest, 30 days sliding. Gets `/api/stats/me`, `/api/stats/compare` (a leaderboard of usernames) and `/api/auth/change-password`. Anonymous games are merged into the account on login or register.
- **Admin** (role `Admin`, policy `Policies.Admin`): the `/api/catalog/admin/*` group (person CRUD, Wikipedia import, image upload, knowledge refresh and summarize, puzzle scheduling, dashboards) and `/api/stats/admin/*`. The admin is seeded from `Identity:Admin:*` (`IdentityInitializer.cs`).
- **Operators**: deploy through Coolify or compose and use Grafana. Secrets come from env (`deploy/.env.example`).
- **Protected resources**: today's solution (name and photo) before solving, other players' game history and stats, the admin catalog, operator LLM spend, the S3 bucket, the DB, and data-protection keys.

## 2. Comparable baseline
No source-grounded comparable product. The CSRF scheme follows Angular's XSRF-TOKEN double-submit convention.

## 3. Stack, deployment, offline limits
- **Backend**: .NET 10 ASP.NET Core minimal APIs as a modular monolith (Catalog, Game, Identity, Statistics; module boundaries are enforced by architecture tests), with EF Core/Npgsql, ASP.NET Identity, HybridCache, AWSSDK.S3, AngleSharp, Microsoft.Extensions.AI (OpenAI, Anthropic, Ollama) and the Jev HTTP engine.
- **Frontend**: Angular 22 SPA.
- **Production** (`deploy/docker-compose.yml`): nginx (frontend container) proxies `/api/` to the backend on 8080. It sets `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` and has no KnownProxies. Postgres is on the internal network `data`. Grafana is published on 0.0.0.0:3000. TLS is terminated outside the repo (Coolify/Traefik).
- **CI**: `ci.yml` (pull_request, contents: read). **Deploy**: `deploy.yml` (push to main, `production` environment, `COOLIFY_TOKEN`).
- **Offline limits**: no .NET SDK, no NuGet cache, no frontend `node_modules`, node 22 below the required 24, and no OS-enforced sandbox. **This run is source-only**: nothing target-controlled is executed, so a candidate cannot reach `confirmed`. Any lead that needs a runtime observation becomes `needs_validation`.

## 4. Entry surfaces and key paths
- **Questions**: `GameEndpoints.cs:28` → `GameService` → `GameSession.Ask` (whitespace collapse, 200 characters, 100 questions per day) → `CachingAnswerEngine` (a cache shared across players, keyed by date+name+knowledge+normalized question) → `LlmAnswerEngine`, `JevAnswerEngine` or `FakeAnswerEngine` → `AnswerVerifier` (checks for name leaks and parse validity; a `Correct` verdict is never checked against the person's names) → Solved → name and image revealed.
- **Wikipedia import** (admin): `WikipediaArticle.FromUrl` (host regex `*.wikipedia.org`) → `WikipediaClient` (the lead image `thumbnail.source` is fetched without a host allowlist; the size cap applies only when Content-Length is present) → `WikipediaArticleParser` → S3 knowledge → `LlmKnowledgeSummarizer` (untrusted article text) → summary JSON → answer-engine system prompt.
- **Image upload** (admin): `PersonCommands` (Content-Type allowlist, 5 MB, no magic-byte check) → S3, then streamed back with the stored Content-Type. nginx `/api/` responses carry no nosniff/CSP.
- **Auth**: `AuthEndpoints.cs` register/login (10/min per IP, lockout 5 attempts / 5 min), logout, change-password (not rate limited). Antiforgery middleware (`ApiAntiforgery.cs`) covers every unsafe `/api` method.
- **Background**: `KnowledgeSummaryBackfill` and `CatalogSeeder` at startup.

## 5. Trust boundaries and strongest controls
- Anonymous to game state: owner key from the cookie/claim only; solved-only reveal (`GameState.cs`, `GameService.cs`).
- Player to answer engine / LLM: prompt wording, `<question>` tags, and the leak verifier.
- Player to operator spend: per-IP fixed-window limiter (`Program.cs:72-80`) and the 100-question daily cap.
- Browser to API: double-submit antiforgery and SameSite cookies.
- User to admin: role policy on the route groups; open registration grants only `User`.
- Admin/Wikipedia to backend network: URL host regex, but no allowlist on the image fetch.
- Edge to backend: forwarded headers trusted from any peer; TLS outside the repo.
- CI to production: pull_request without secrets; the deploy environment holds the token.

## 6. Starting paths
`src/backend/Host/GuessWho.Api/Program.cs`, `src/backend/Shared/GuessWho.SharedKernel.Infrastructure/`, `src/backend/Modules/*/GuessWho.*.Infrastructure/Endpoints/`, `src/backend/Modules/Game/`, `src/backend/Modules/Catalog/GuessWho.Catalog.Infrastructure/{Wikipedia,Summaries,Storage}/`, `src/backend/Modules/Identity/`, `src/backend/Modules/Statistics/`, `src/frontend/src/app/`, `deploy/`, `.github/workflows/`.

## 7. Prior coverage
No prior run or ledger exists. Every unit has `prior_status: none`.

## 8. Companion selection
- **AI-AND-LLM**: the player question and Wikipedia text reach LLM prompts, and model output decides game state.
- **WEB-PROTOCOL-AND-AUTH**: cookie sessions, CSRF, forwarded headers, password change and lockout.
- **RESOURCE-EXHAUSTION**: paid LLM calls per question, and the unbounded image download.
- **DATA-ISOLATION**: per-player game and stats ownership, and the anonymous merge.
- **CLOUD-AND-DEPLOYMENT**: compose ingress, Grafana, secrets, proxy trust.
- **SUPPLY-CHAIN**: GitHub workflows and Docker builds.
- **CLIENT-SIDE**: the Angular SPA renders server data and URLs.
- **Excluded**: MEMORY-SAFETY (managed code only), DESKTOP-MOBILE (no native app or IPC), PROTOCOLS-RPC (no RPC or broker; HTTP only).
