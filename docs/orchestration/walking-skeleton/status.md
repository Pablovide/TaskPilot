# Walking skeleton orchestration status (task 2.7)

Lead: Claude Code on `feat/walking-skeleton`. Resume with `/orchestration <phase>`. Pablo is not available: no question is asked,
every open point is a DECISION line below.

## Environment

| Item | State |
|---|---|
| Baseline | `dotnet build -c Release` 0 warnings; `dotnet test -c Release` 854 passed; format clean; web `lint` / `typecheck` / `build` pass |
| Orca CLI | 1.4.241, runtime reachable |
| Docker | CLI 20.10.22, Compose v2.15.1 installed; daemon NOT running: all container steps NOT RUN (config validation only) |
| Toolchain | .NET SDK 10.0.301, Node v26.0.0 (web declares 24.x) |
| Base | `feat/walking-skeleton` from `main` @ 2c9d7d5 (`feat/architecture` is already an ancestor of main) |
| Figma | MCP reachable; six reference PNGs exported to `docs/design/figma/` |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (baseline, branch, packages, Figma PNGs, status, 6 briefs + contract) | done |
| 2 | Dispatch WS1, WS2, WS3, WS5 in parallel (run_635319c0d3e7); WS4 after WS3 merged; WS6 last | done |
| 3 | Integrate WS1, WS2, WS3, WS5, WS4, WS6 | done (order in L-notes), build clean after each |
| 4 | Lead changes | done: no migration needed (L2), ADR index 0046-0065, architecture README, overview same-origin flow, Worker `/health`, Api.Tests project |
| 5 | Cross-review | cycle 1 done (18 findings, resolved below); WS6b/WS6c re-ran the e2e on the real stack; no cycle 2 needed (fixes verified by WS6c and unit tests) |
| 6 | Verification | see Final summary |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| 1 | Claude Code | task_a1dba38aa004 | ctx_a5a599236915 | `~/orca/workspaces/TaskPilot/feat-walking-skeleton-ws1` |
| 2 | Codex | task_381681a3f491 | ctx_4b9e6480a436 | `~/orca/workspaces/TaskPilot/feat-walking-skeleton-ws2` |
| 3 | Claude Code | task_557eb5a00b82 | ctx_ddc5f03754a5 | `~/orca/workspaces/TaskPilot/feat-walking-skeleton-ws3` |
| 4 | Claude Code | task_cbacbff4ca2f | ctx_a56249631921 | `~/orca/workspaces/TaskPilot/feat-walking-skeleton-ws4` |
| 5 | Codex | task_e93248fc8235 | ctx_dbaa23e56ce4 | `~/orca/workspaces/TaskPilot/feat-walking-skeleton-ws5` |
| 6 | Claude Code | task_d2f19412b8ad | ctx_753d040dc228 | `~/orca/workspaces/TaskPilot/feat-walking-skeleton-ws6` |

## DECISION lines (lead)

- DECISION L1: base path is `/api/v1`, not `/api`. Why: the repo already holds an accepted contract (ADR 0030/0032/0034,
  `docs/api/openapi.yaml`) and 501 controller stubs under `/api/v1`; D3/D4 describe the same operations. Rejected: adding parallel
  `/api/...` routes (duplicates the contract, breaks contract-first).
- DECISION L2: no new refresh-token model and no migration expected. Why: `User.IssueRefreshToken`, `RefreshToken` entity and table
  `RefreshTokens` already exist (schema.md). Rejected: a second model per D3's conditional.
- DECISION L3: ADR ranges shifted to 0046-0065 (0030-0045 taken by api-contracts).
- DECISION L4: `docs/ui-design-system.md` is missing, so D7's "verbatim @theme" source does not exist. WS3 authors it from the Figma
  Foundations/Components pages and owns it; WS4/WS6 start after WS3 is merged. Rejected: lead writing it (it is WS3's design work).
- DECISION L5: D10 package versions aligned to the repo's 10.0.13 pin (Identity.Core, JwtBearer 10.0.13; 10.0.14 broke the central
  transitive pin on `Microsoft.Extensions.DependencyInjection.Abstractions`). RabbitMQ.Client 7.2.2, TanStack Query 5.105.0,
  Playwright 1.64.1. Added `"e2e": "playwright test"` script to `web/package.json`.
- DECISION L6: shared contract and amendments live in `contract.md`; each brief references it instead of repeating it (workers
  branch from this commit so the file is in their worktree).
- DECISION L7: Docker unavailable (daemon down). Starting Docker Desktop is out of scope for an unattended run; compose `up`, image
  builds, and the Playwright run against the stack are NOT RUN. WS6 still writes the specs and CI runs them.

- DECISION L8: Orca `worker-start` has no per-dispatch permission flag; workers run with the user's own agent-launch setting (structured mode, `user_default`). Briefs forbid prompting; any approval stall is handled as a checkpoint.
- DECISION L9: WS3 merged first (6899616), ahead of WS1/WS2, because WS4 depends on it; merge order among WS1/WS2/WS5 unchanged.
- RISK R1: `next build` printed a SecurityFatalError once (Next 16.4.0 advisory check) and passed on an immediate re-run; the check queries the npm advisory service. If it recurs in Docker/CI, bump `next` to the fixed patch release (same package, not a new dependency).
- DECISION L10: WS5 merged before WS1/WS2 (no conflicts, 854 tests green). Next bumped 16.4.0 -> 16.4.3 (exact pin) because `next build` hit the SecurityFatalError repeatedly (WS5 saw it consistently); three consecutive builds pass after the bump. R1 closed.
- DECISION L12: Worker converted to the Web SDK (lead-only csproj) and serves `/health` (8081) with custom `IHealthCheck` classes (database, RabbitMQ) that wrap WS5's Infrastructure probes; compose and Dockerfile healthchecks issue an HTTP GET via bash `/dev/tcp`; the readiness-marker file was removed; ADR 0061 updated. Closes the WS5 open item.
- DECISION L11: WS1 merged (Program.cs conflict with WS5 resolved by keeping both registrations). Lead created `src/TaskPilot.Api.Tests` from WS1's proposed csproj (A7: new test projects are lead-only) and added it to the solution: 877 + 36 tests green, 0 warnings, format clean. WS1's env var needs were already covered by WS5's `.env.example`/compose.
- WS2 (Codex) stopped once on a rejected `Start-Process dotnet run`; follow-up message sent telling it not to start long-running processes and to continue from its uncommitted worktree state.
- DECISION L13: dropped `web/src/proxy.ts` (D6 edge redirect). Why: `tp_refresh` is `Path=/api/v1/auth` per ADR 0032 (and D3), so the Next proxy never sees it on page requests and login looped (found by WS6 against the real Api). The `(app)` layout guard already redirects to `/login` when RefreshSession fails, which satisfies the D11 redirect assertion. Rejected: widening the cookie path to `/` (sends the refresh token on every request, contradicts ADR 0032); a second JS-readable session cookie (extra surface for no gain).
- DECISION L14: applied WS6's `BoardReadStore` fix (EF could not translate the nested value-object joins/ordering; the board returned 500): assignee names are resolved in a second query and rows are ordered in memory. Known cost: the names query reads all users' display names, acceptable at skeleton scale; recorded for a later optimisation.
- Phase 3 integration order actually run: WS3, WS5, (Next bump), WS1 (+Api.Tests project), WS4, WS2, WS6. Each merge built clean; final tree: 0 warnings, format clean, 879 Domain + 36 Api tests, web lint/typecheck/build pass.
- Phase 5 dispatch: reviewer task_4a8b6191c751 / ctx_1c23f587d916 (worktree feat-walking-skeleton-review1); WS6b e2e re-run task_ddb7b8f53a72 / ctx_6463b7c37d40 (worktree feat-walking-skeleton-ws6b).

## Cross-review cycle 1 (docs/orchestration/walking-skeleton/review1.md, 18 findings: 1 high, 5 med, 12 low)

| # | Resolution |
|---|---|
| 1 high | fixed: `web/Dockerfile` build arg/ENV `API_INTERNAL_URL=http://api:8080` (default), compose `build.args`; docs updated. Runtime confirmation needs Docker: NOT RUN here, the CI `e2e` job is the check |
| 2 med | fixed: `UseForwardedHeaders` (XForwardedFor, one hop, private networks only) before rate limiting |
| 3 med | fixed: Board/Projects controllers use `ToActionResult`/`ToProblem` and `BoardMappings`/`ProjectMappings` (404 is now problem+json) |
| 4 med | fixed: one `ProjectVisibility.VisibleTo` rule for both read stores; `IProjectAccessService` kept as the guard for future per-task endpoints, auth.md corrected |
| 5 med | accepted: concurrent-refresh fork needs a concurrency token (migration, lead-only) or grace window; tracked as follow-up, single-flight already limits it to multi-tab races; documented in review1 |
| 6 med | fixed: published ports bound to 127.0.0.1; SQL `sa` for apps and Development env accepted for the dev stack (documented) |
| 7 low | accepted: placeholder-key rejection in non-Development deferred to production hardening |
| 8 low | fixed: `Seed__DemoPassword` in `.env.example` and compose, distinct from the admin password |
| 9 low | accepted: security headers/CSP deferred (no external content yet; revisit with TLS deployment) |
| 10 low | accepted: DTO `required` + per-project role wait for per-project roles in the domain; global role documented |
| 11 low | partly fixed: `lastActivityAt` added to web types; other optional fields kept so the client degrades, generated types are a later task |
| 12 low | (a) fixed: big-endian rowversion; (b)-(d) accepted (L14) |
| 13 low | accepted: three small health-check classes, hosts need IHealthCheck, Infrastructure has no framework reference |
| 14 low | fixed: task key in `font-mono` |
| 15 low | fixed: overview deployment text and diagram |
| 16 low | fixed: env vars (`Seed__DemoPassword`); RateLimiting__* stay optional config keys documented in auth.md |
| 17 low | accepted: image HEALTHCHECK in Api Dockerfile is weaker than compose; compose is the source of truth |
| 18 low | accepted: Login does not require X-Requested-With (cookie is set, not read); contract wording "cookie endpoints" |

- DECISION L15: WS6c (e2e on the final tree) found `Content-Type: application/json` on a 404 problem (MVC negotiation overrides `ObjectResult.ContentTypes`). Fixed in the shared helper with `ProblemObjectResult` (always `application/problem+json`) plus a unit test.

## Final summary

**Verification on `feat/walking-skeleton` (final tree)**

| Check | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | clean |
| `dotnet test -c Release` | 879 Domain.Tests + 37 Api.Tests pass (baseline 854) |
| web `lint` / `typecheck` / `build` | pass (Next 16.4.3) |
| `docker compose config` with `.env` copied from `.env.example` | valid |
| `ci.yml` | YAML parses; actionlint not installed |
| Playwright smoke + screenshots (4 specs) | PASS against the REAL Api (SQL Server LocalDB scratch DB) + `next start`, no patches (WS6b, WS6c) |
| `docker compose up --build`, healthchecks, Playwright against the container stack, `down -v` | **NOT RUN**: Docker daemon not running on this machine. The CI `e2e` job is the first run; review finding 1 (rewrite destination frozen at build) was fixed blind via a build arg and must be confirmed there |

**What was done:** login, app shell, projects page and read-only board on the existing `/api/v1` contract; JWT + rotating refresh cookie auth
with reuse revocation, rate limiting, policies, bootstrap admin and idempotent demo seed; projects and board read API with a single
visibility rule; design tokens and the Figma component library in code with a `/dev/components` gallery; RabbitMQ dispatcher/topology and a
Worker consumer (load, log, ack) with `/health`; compose, Dockerfiles, e2e CI job; Playwright specs and three screenshots in
`docs/orchestration/walking-skeleton/screens/`.

**One-command run:** `cp .env.example .env && docker compose up --build`, open http://localhost:3000, sign in with `Admin__Email` /
`Admin__Password` from `.env` (defaults `admin@taskpilot.local` / `ChangeMe_Admin!Passw0rd`). Demo members `ada@taskpilot.example` and
`grace@taskpilot.example` use `Seed__DemoPassword`. Details: `docs/dev/running-locally.md`. Stop and wipe: `docker compose down -v`.

**DECISION lines:** L1-L15 above; per-workstream DECISION items are in `ws1-report.md` ... `ws6c-report.md`.

**ADRs left Proposed** (0046-0058, 0063-0065; 0059-0062 Accepted). Pablo to confirm: 0032 (refresh cookie, from the api-contracts task) is now implemented as written; 0046-0050 auth, 0051-0053 read model, 0054-0058 web, 0063-0065 e2e.

**Deviations from the wireframes:** no "Create account" link and no "JWT + refresh token" caption (D2); no team switcher, repo URL, "with AI" count or avatar stack on project cards, no "Add task" or drag hint, no pipeline tags under cards (data not in the domain or out of scope); "+ New project" and other not-built actions rendered Disabled with "Available in a later iteration"; the hi-fi indigo brand replaces the low-fi greys on 01/02 (D7); task key now mono as in Figma.

**Deviations from the contract in the prompt:** base path `/api/v1` and header `X-Requested-With: TaskPilot` (L1); no edge cookie redirect, client-side route guard (L13); Worker became a Web-SDK host (L12); WS3 transcribed tokens from the PNGs because the Figma MCP reported "nothing selected" for node reads (docs/ui-design-system.md).

**Known follow-ups (accepted):** concurrent refresh from two tabs can fork the token family and force a logout (review #5, needs a migration or grace window); security headers/CSP; reject placeholder JWT key outside Development; DTO fields optional vs required; names query loads all users (L14); Next rewrite destination is build-time, so changing `API_INTERNAL_URL` needs an image rebuild; port 8080/1433/5672 are published on 127.0.0.1 for development only.
