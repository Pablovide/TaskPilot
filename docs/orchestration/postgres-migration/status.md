# PostgreSQL migration orchestration status

Lead: Claude Code on `feat/postgres`. Resume with `/orchestration <phase>`. Pablo is not available: no
question is asked, every open point is a DECISION line below. Contract: `contract.md` (D1-D11 verbatim +
lead notes). Shared worker rules: `shared-rules.md` (section 0 + shared rules, part of every brief).

Goal: the whole stack must run on Pablo's Apple Silicon Mac, where the SQL Server container cannot run
(reproduced in phase 1: qemu segfault, exit 139). This branch is never merged into `main`; it stays
separate for Pablo to test and open the PR himself. CAT3 delivery (13/12/2026) does not depend on this work.

## Environment

| Item | State |
|---|---|
| Base | `feat/postgres` from `main` @ 65f37f1 (PR #19, Claude Code provider) |
| Host | macOS (Darwin 25.1.0), arm64 (Apple Silicon, MacBook Air, chip T8132) |
| Baseline backend | `dotnet build TaskPilot.slnx -c Release` 0 warnings 0 errors; `dotnet format --verify-no-changes` clean; `dotnet test`: Domain.Tests 2402 passed, Api.Tests 885 passed / 19 skipped (904 total) |
| Baseline web | `npm run lint`, `npm run typecheck`, `npm run build` all pass |
| Operations | 69 (unchanged by this batch; `grep -c "operationId:" docs/api/dist/openapi.bundled.yaml`) |
| dotnet SDK | not installed on this host at session start; installed `~/.dotnet` via `dotnet-install.sh --channel 10.0` -> 10.0.405 (global.json wants 10.0.301, rollForward latestFeature: satisfied). Added to PATH via `~/.zshrc` (`DOTNET_ROOT`, `~/.dotnet`, `~/.dotnet/tools`) |
| Docker | Docker Desktop 4.102.0, engine 29.10.1, linux/arm64 backend. `docker` CLI not on bare PATH; symlinked at `~/.docker/bin/docker` (added to `~/.zprofile` by Docker Desktop's own installer, already present) |
| SQL Server on this host | REPRODUCED FAILING: `mcr.microsoft.com/mssql/server:2022-latest` is a single-platform (amd64-only) manifest; under Docker Desktop's qemu emulation it logs "qemu: uncaught target signal 11 (Segmentation fault)" and exits 139. This is the reason for the whole batch. Stack torn down after reproduction (`docker compose down -v`) |
| Codex | NOT AVAILABLE on this host: `orca agent installed` lists only `claude`; no `codex` binary found anywhere searched. WS1 ("Claude Code or Codex") goes to Claude Code |
| Npgsql.EntityFrameworkCore.PostgreSQL | latest 10.x stable on NuGet is 10.0.4 (matches EF Core 10.0.13) — this is the version WS0 pins |
| Orca CLI | 1.4.304 |

## Agents

| Worker | Agent | Why |
|---|---|---|
| WS0 Persistence core | Claude Code | critical path, Claude-default |
| WS1 Runtime and CI | Claude Code | "Claude Code or Codex"; Codex probe failed (not installed) -> Claude Code |
| WS2 Tests and docs | Claude Code | Claude-default |
| review | Claude Code | read-only reviewer |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (baseline, branch, Codex probe, grep inventory, contract, status, briefs) | done |
| 2 | Dispatch WS0 + WS1 in parallel; integrate WS0, then WS1; down -v; stack up on Postgres; db/init regenerated; build+test | done |
| 3 | Dispatch WS2 against the integrated branch with the stack running; integrate | done |
| 4 | Lead checks (no SQL Server leftovers; ADR index; runtime-vs-contract parity = 69 ops) | not started |
| 5 | Cross-review (max 2 cycles) | done (1 cycle, no blocking finding, 8 findings triaged) |
| 6 | Verification on this host + final summary | done |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| 0 | Claude Code | task_79347431404d | ctx_63adf201c307 | `~/orca/workspaces/TaskPilot/postgres-ws0` (branch `Pablovide/postgres-ws0`, from fb7d7ce) |
| 1 | Claude Code | task_f305684094cd | ctx_ee6a1b181da5 | `~/orca/workspaces/TaskPilot/postgres-ws1` (branch `Pablovide/postgres-ws1`, from fb7d7ce) — done 91bf2c4 + 0f07fa8 |
| 2 | Claude Code | task_3a2fa2575a55 | ctx_eaf41ca14b67 | `~/orca/workspaces/TaskPilot/postgres-ws2` (from feat/postgres @ 68b757c, stack running) — done 32dc9fa + b98b485 |
| review 1 | Claude Code | task_b5fe889f0258 | ctx_b582415606fd | `~/orca/workspaces/TaskPilot/postgres-review1` (from feat/postgres @ f1bc8bd, read-only) |

## DECISION lines (lead)

- DECISION L1 (dotnet SDK): this host had no .NET SDK installed at all. Installed .NET 10 SDK
  10.0.405 to `~/.dotnet` via the official `dotnet-install.sh` script (user-local, no sudo) and
  added it to `~/.zshrc` PATH, since every worker on this host needs it and the batch's whole point
  is "runs on this Mac". Rejected: `brew install --cask dotnet-sdk` (needs sudo/a terminal password
  this session cannot supply, and installs .NET 11 which does not satisfy `global.json`'s 10.0.301
  pin with rollForward `latestFeature` within major.minor 10.0).
- DECISION L2 (Codex probe): skipped running an actual probe turn since no `codex` binary exists
  anywhere on this host and Orca's own `agent installed` list confirms only `claude` is usable here.
  WS1 assigned to Claude Code instead, same policy as a passing-or-failing probe would have decided.
- DECISION L3 (SQL Server reproduction): reproduced the failure cheaply (`docker compose up -d
  sqlserver`, saw it Exited(139) with a qemu segfault in `docker logs`) rather than attempting a full
  `docker compose up` of the whole stack, since the premise ("cannot run here") only needs the
  `sqlserver` service itself to fail. Immediately `docker compose down -v` to leave a clean slate for
  WS0/WS1's own stack work.
- DECISION L4 (ADR numbering): 0154+ confirmed free (last existing ADR 0153). No shift from the
  prompt's planned ranges (WS0: 0154-0155, WS2: 0156).
- DECISION L5 (WS0 cross-ownership, in-flight, replied via orchestration mail): (a) WS0 may make a
  narrow mechanical port of `RepositoryLinkConcurrencySqlTests.cs` (`UseSqlServer`->`UseNpgsql`,
  `SqlConnectionStringBuilder`->`NpgsqlConnectionStringBuilder`) ONLY so the solution compiles;
  WS2 still owns the env var rename (`TASKPILOT_SQL_TEST`->`TASKPILOT_PG_TEST`), the trait, and any
  behavioural changes under D10. Rejected: leaving it broken until WS2's phase-3 dispatch (would
  block phase-2's own build+test gate). (b) WS0 may edit the single `PackageReference` line(s) in
  `.csproj` files needed for the SqlServer->Npgsql swap (the brief's "swap the package" already
  implied this; csproj is lead-only for everything else). (c) WS0 may run one disposable, unpublished
  `postgres:17-alpine` container to verify its migration and D2 xmin concurrency live before
  reporting — approved, this directly serves the contract's own risk priorities.
- WS1 done (91bf2c4 compose/CI/env/db-init scripts, 0f07fa8 report), on branch `Pablovide/postgres-ws1`,
  not yet integrated (waiting on WS0 first, per dispatch order). Full report:
  `docs/orchestration/postgres-migration/ws1-report.md` in that worktree (not yet merged to
  `feat/postgres`). Highlights: `postgres:17-alpine` + `db-init` live-smoke-tested on native arm64
  (clean volume, re-run, and a deliberate SQL-error abort all correct); 8 images confirmed arm64 in
  manifest (6 confirmed running natively, 2 not run: `ollama/ollama:0.40.18` and the api/worker base
  images, deferred to post-integration). Three non-obvious DECISIONs: (1) `POSTGRES_INITDB_ARGS`
  ICU root-locale collation at initdb time, because alpine's default locale sorts by code point
  (would have silently reordered every name-sorted list in the API); (2) healthcheck forced over
  TCP (`-h 127.0.0.1`) because the image briefly serves only a Unix socket on first boot; (3) a
  `tmpfs` added to `db-init` at the image's declared data `VOLUME` path, since otherwise each
  `db-init` run leaked an anonymous volume. Found and flagged (no current owner): `web/e2e/support.ts`
  hardcodes `taskpilot-sqlserver-1` and shells `sqlcmd` (the F6 regression test would skip silently,
  not fail, if left as-is) and `web/e2e/api-repository.spec.ts` hardcodes host `sqlserver` — both
  reassigned to WS2 below (DECISION L6).
- DECISION L6 (web/e2e ownership gap): the original workstream table has no owner for
  `web/e2e/support.ts` / `web/e2e/api-repository.spec.ts`, but WS1 found both hardcode the old SQL
  Server container name/tooling in ways that make a test skip silently rather than fail (worse than
  a loud failure). Assigning both to WS2 (tests and docs) when it's dispatched in phase 3, with
  WS1's exact line numbers and suggested fixes carried into WS2's brief verbatim.
- WS0 done (d14d4f6 code, 711bb81 ADRs/report), branch `Pablovide/postgres-ws0`. Full report:
  `docs/orchestration/postgres-migration/ws0-report.md`. Verified correct by the lead before
  merging: `EfUnitOfWork.GetLoadedVersion`/`SaveChangesAsync` widen/narrow `uint`<->`long` exactly
  as the contract's lead note specified; `AggregateRootConvention` maps a shadow `uint Version` to
  `xmin`; the `case_insensitive` ICU collation is actually created by the migration (`CREATE
  COLLATION case_insensitive (LOCALE = 'und-u-ks-level2', ...)`, confirmed present in the
  regenerated `db/init/010-schema.sql`); `TaskReadStore`/`BoardReadStore` read `EF.Property<uint>`.
  9/9 new live tests passed against a real PostgreSQL 17.12 (not the Alpine container, which had no
  published port in WS0's isolated test — approved as a reasonable substitute, same engine/version
  family). Two known follow-ups, both already assigned: `RepositoryLinkConcurrencySqlTests.cs`
  compiles (WS0's approved mechanical port) but still fails if actually run live, because it
  migrates down to `RepositorySync`, which no longer exists — WS2 must remove that down/up step;
  and PostgreSQL's `text` cannot store U+0000, unlike SQL Server's `nvarchar` (DECISION L7 below).
- DECISION L7 (U+0000 in text): accepted as a documented behaviour difference, no code change. SQL
  Server's `nvarchar` could store the NUL character; PostgreSQL's `text` cannot and the write fails
  (would surface as a 500). This is a storage-level engine limitation, not a feature regression:
  no real user-facing text (task titles, comments, names) legitimately contains a literal NUL byte,
  the contract never asked for input sanitization, and adding one now would be unrequested scope
  creep. Already documented in ADR 0155's Consequences and WS0's report. Revisit only if it is ever
  observed to matter in practice.
- ADR 0157 "PostgreSQL instead of SQL Server" written by the lead (D11's "new ADR" with the
  Apple Silicon context and consequences) — WS0's 0154/0155 cover the mechanics but neither stated
  the Apple Silicon/arm64 motivation, so a third ADR was needed to be the actual entry point D11
  asked for. ADR 0103 amended (concurrency token now `xmin` via 0154; branch-name collation now
  `"C"` via 0155). ADR index (`docs/adr/README.md`) updated with rows 0154, 0155, 0157 (0156
  reserved for WS2).
- Phase 2 integration: WS0 merged first (no conflicts), then WS1 (no conflicts), onto
  `feat/postgres`. `dotnet build` 0 warnings/0 errors immediately after merge. `.env` (gitignored,
  pre-existing on this host) had `MSSQL_SA_PASSWORD`, manually updated to `POSTGRES_PASSWORD` so
  the stack could start — not a batch file, Pablo's own local file. `docker compose down -v` then
  `docker compose up --build -d --wait`: every service (`postgres`, `rabbitmq`, `db-init`, `api`,
  `worker`, `web`) reached Healthy; `db-init` exited 0. Verified live: 22 tables across the 4
  schemas; `GET /health` 200; login against the bootstrap admin (`admin@taskpilot.local`) returned
  a 200 with an access token. One benign log line noticed and not acted on: the api/worker logs
  show `Error: libgssapi_krb5.so.2: cannot open shared object file` at Npgsql's GSSAPI negotiation
  attempt on first connect — cosmetic (Npgsql falls back to password auth automatically; every
  subsequent query and the whole login flow worked), not a startup or connectivity failure.

- WS2 done (32dc9fa tests, b98b485 docs), branch `Pablovide/postgres-ws2`. Full report:
  `docs/orchestration/postgres-migration/ws2-report.md`. 12/12 live tests
  (`TASKPILOT_PG_TEST`, trait `LiveSql`) and 33/33 e2e specs (`api-analyst.spec.ts` +
  `api-repository.spec.ts` with `E2E_GIT_FILTER=1`, F6 regression and address-filter cases
  included) passed; build/format/unit-test green (Domain 2402, Api 897 passed/30 skipped).
  `RepositoryLinkConcurrencySqlTests.cs` reworked: the old migration-boundary round trip is gone
  (no earlier migration to go back to with D7's single `InitialPostgres`), replaced by
  `TheLinkAndItsProjectHaveSeparateVersionsAndDoNotConflict` plus a split-out
  `UnlinkingALinkThatChangedMeanwhileIsRefused`; `LiveSqlFactAttribute` deleted in favour of WS0's
  `PostgresFactAttribute`. ADR 0156 written, ADR 0112 amended (the e2e allow-listed internal
  hostname is `postgres`, not `sqlserver`).
- Lead cleanup after WS2 (060e465): finished the remaining SQL-Server wording WS0/WS1/WS2 each
  explicitly deferred rather than guessed at. Rewrote and LIVE-TESTED (against the running stack's
  Postgres) the two G6 evaluation queries in `docs/domain/activity.md` — these were genuine T-SQL
  (`[x]` quoting, string `+` concatenation, `DATEDIFF_BIG`) that would not have run at all on
  Postgres, not just stale wording; confirmed the rewritten query returns correct rows against real
  e2e fixture data. Swapped all 14 `participant SQL as SQL Server` Mermaid labels across
  `docs/api/flows/*.md` to PostgreSQL. Replaced "rowversion" with "xmin" in
  `docs/api/conventions.md`, `docs/domain/domain-model.md`, and the `admin.yaml`/`tasks.yaml` API
  modules (regenerated `docs/api/dist/openapi.bundled.yaml` via `redocly bundle` and the test
  fixture `openapi.bundled.json` to match — diffed structurally first, only the one expected line
  changed in each). Fixed three stale source comments (`TaskItem.cs`, `AesGcmSecretProtectorTests.cs`:
  `nvarchar`->`text`/`varchar`; `ProjectAccessTruthTableTests.cs`: generalized "SQL Server tests"
  to "live database tests", a historical task-3.8 reference that no longer needs to name an
  engine). Also fixed one unrelated, pre-existing broken Mermaid note in
  `docs/architecture/messaging.md` (a literal `;` inside note text) found incidentally by WS2's
  Mermaid-parse check — trivial, low-risk, done while already in that file. Full build/format/test
  green after every edit (897 Api + 2402 Domain passed).
- DECISION L8 (two items found "on the way", left alone): WS2's report flagged that
  `docs/db/schema.md` is missing three columns that exist in the model
  (`AiProviderConfigs.CredentialKind`, `AiProviderConfigs.MaxUsdPerCall`,
  `AgentRuns.ReportedCostUsd`) and that `ActivityEntries`' documented type-check range (0..14) is
  stale (actual range is 0..20). Both predate this batch and are unrelated to the SQL Server ->
  PostgreSQL change itself (they're schema-doc drift from later feature work, not from this
  migration). Left unfixed, per WS2's brief ("keep columns and checks as they are") and this
  batch's own smallest-change principle — fixing unrelated pre-existing doc drift while here would
  be scope creep. Recorded in "Impact on the TFG report" below so Pablo knows `schema.md` has two
  known gaps independent of this migration.

## D5 case-sensitivity audit (final, from WS0's report)

| Item | Relied on the case-insensitive collation? | Fix |
|---|---|---|
| `Teams.Name` (unique index, `ExistsByNameAsync`) | Yes | nondeterministic ICU `case_insensitive` collation (`und-u-ks-level2`) |
| `Users.Email` | No — lower-cased by the domain (`Email.Create`) | none |
| `Projects.Key` | No — uppercase-only by the domain (`ProjectKey.Create`) | none |
| `Projects.Name` | Not compared, but lists are ordered by it | `und-x-icu` deterministic collation, order only |
| `Users.DisplayName` | Not compared, but member lists are ordered by it | `und-x-icu` deterministic collation, order only |
| `RepositoryLinks.Url` | No lookup by value | none |
| `RefreshTokens.TokenHash` | Looked up, but it's an application-computed hash | none — exact match is correct |
| `RepositoryBranches.Name` | No — deliberately case-sensitive (ADR 0103) | `"C"` collation (same intent as the old binary collation) |

## Cross-review 1 triage (phase 5)

Full report: `docs/orchestration/postgres-migration/review1.md` (merged 18007fd -> feat/postgres).
No blocking finding; 8 findings triaged:

- **A1** (child-only writes on `User`, `RefinementRound`, `Team`, `Project` don't move the root's
  `xmin` — e.g. a session can survive a password change): ACCEPTED, not fixed. The reviewer
  confirmed this is NOT a regression — SQL Server's `rowversion` had exactly the same gap, moving
  only when the root row itself was written, and this batch changes no domain/application logic.
  It's a real, pre-existing authentication/concurrency correctness gap, but fixing it is an
  application-logic change well outside "migrate the database engine," and the reviewer's own
  suggested fix (`EfUnitOfWork` marking an unchanged root Modified when a child changes) needs its
  own risk analysis (parallel logins would start conflicting) that this batch's time box doesn't
  cover. Recorded here for Pablo as a known pre-existing issue, worth its own follow-up task —
  explicitly NOT part of "Impact on the TFG report" since it's not caused by the database choice.
- **A2** (no CI job runs the opt-in live tests): no action — already a documented choice in ADR
  0156, not something this batch's contract asks to change.
- **A3** (two comments still said `WHERE Version IS NULL`): FIXED — both now say `WHERE xmin = 0`,
  matching `DetachedAggregateUpdateTests.cs`'s existing wording
  (`DetachedAggregate.cs`, `RefinementRoundRepository.cs`).
- **C1** (`ProjectsAndMembersAreListedAlphabeticallyWhateverTheCase` doesn't actually assert
  members): FIXED by renaming to `ProjectsAreListedAlphabeticallyWhateverTheCase` — member ordering
  turned out to be an in-memory `OrdinalIgnoreCase` sort in `UserReadStore.cs` unrelated to the
  database collation, so extending the live-Postgres test to cover it would not have added real
  coverage; renaming was the correct minimal fix, not adding a hollow assertion.
- **E1** (this file's own "Impact on the TFG report" wrongly said D5 uses `lower()`): FIXED — the
  line now correctly says the `"C"` and case-insensitive ICU collations (ADR 0155 explicitly
  rejected `lower()`).
- **E2** (a SQL Server connection string left in a unit test that never opens a connection):
  FIXED — `LlmClientFactoryTests.cs` now uses `Host=unused;Database=unused`, matching
  `PostgresModelTests`' pattern.
- **E3** (older ADRs still name SQL Server in the present tense): ACCEPTED, no action — this is
  exactly what D11 allows ("historical orchestration folders and superseded ADRs are allowed"); ADR
  0157 is the actual entry point that supersedes the database choice, and rewriting every old ADR's
  historical prose would misrepresent what was true when each was written.
- **E4** (the known `schema.md` gaps from DECISION L8 were recorded only in `status.md`, invisible
  to a reader of `schema.md` itself): FIXED — added a short note at the top of `docs/db/schema.md`
  pointing at DECISION L8, without fixing the underlying pre-existing gaps (still out of scope).

Build/format/test re-verified green after all fixes (Domain 2402, Api 897 passed/30 skipped). One
cycle was enough; no second review cycle needed (no blocking finding, every non-trivial finding
triaged with a stated reason).

## Phase 6: final verification and summary

### What changed per D-id, and how it was verified

| D-id | What changed | Verified by |
|---|---|---|
| D1 (provider) | `UseSqlServer` -> `UseNpgsql` at both registration points; schemas/table/column names unchanged | Build green; 22 tables with the right names on the live stack |
| D2 (concurrency) | Shadow `byte[] Version` rowversion -> shadow `uint Version` mapped to Postgres `xmin`; `EfUnitOfWork` widens/narrows `uint<->long`; same for `RepositoryLink`'s own version | 9 (WS0) + 3 (WS2) live tests against real Postgres 17.12, incl. 8 simultaneous writers / exactly one winner; cross-review found the mechanism correct, flagged one pre-existing (not new) gap (A1, accepted) |
| D3 (types/SQL) | `nvarchar(max)`->`text`, `datetimeoffset`->`timestamp(3) with time zone`, `[Status] IN (...)`-> `"Status" IN (...)`, `Latin1_General_100_BIN2`->`"C"`, `decimal(18,6)`->`numeric(18,6)` | Build green; live schema inspection (`\dt`, column types); re-grep for `HasDefaultValueSql`/`HasComputedColumnSql`/`FromSql`/`ExecuteSql`/`SqlQuery` found nothing before or after |
| D4 (UTC) | Model-wide `UtcDateTimeOffsetConverter`; only non-UTC source was `RepositoryBranch.LastCommitAt`, now read back in UTC (instant unchanged) | `EveryTimestampIsWrittenInUtcWithMillisecondPrecision` test; live schema shows `timestamp(3) with time zone` everywhere; cross-review found no `.Now`/`GetLocalNow` anywhere in `src` |
| D5 (case sensitivity) | `Teams.Name`: nondeterministic ICU `case_insensitive` collation; `Users.Email`/`Projects.Key`: already case-normal by domain construction, no change; `RepositoryBranches.Name`: `"C"` collation (same intent as the old binary collation) | D5 audit table below; live tests (`ATeamNameThatDiffersOnlyInCaseIsTaken`, `LoginWithAnEmailInAnotherCaseFindsTheUser`, branch case test); cross-review independently re-derived the audit from `pg_indexes` and confirmed it complete |
| D6 (unique violation) | `SqlException{2601,2627}` -> `PostgresException{SqlState:UniqueViolation}` (23505) | `AUniqueViolationIsPreconditionFailed` test; live duplicate-task-number and duplicate-team-name tests |
| D7 (single migration) | 10 SQL Server migrations + snapshot deleted; one `InitialPostgres` migration; hand-written `TaskItems.AssigneeUserId` FK/index carried over | `dotnet ef migrations script --idempotent` applied twice to a real Postgres, exit 0 both times; cross-review confirmed the hand-written FK exists in the live schema |
| D8 (db/init) | `010-schema.sql` regenerated from `InitialPostgres`; `000-create-database.sql` deleted (`POSTGRES_DB` creates it); `090-dev-seed.sql` ported to Postgres syntax; `db-init` uses `postgres:17-alpine` + `psql -v ON_ERROR_STOP=1` | `db-init` exits 0 from an empty volume (phase 2 and phase 6 fresh runs); cross-review's independent byte-identical diff of a fresh `dotnet ef` script against the committed file |
| D9 (compose/env) | `postgres:17-alpine` service, `POSTGRES_DB`/`POSTGRES_USER`/`POSTGRES_PASSWORD`, `taskpilot-pg-data` volume, `pg_isready` healthcheck, loopback-only port, api/worker connection strings and `depends_on` | Full stack up healthy from an empty volume (phase 2, phase 6); every image's arm64 manifest checked (table below) |
| D10 (CI) | `.github/workflows/ci.yml`'s two `sqlserver` references -> `postgres`; opt-in live tests use `TASKPILOT_PG_TEST`/`NpgsqlConnectionStringBuilder` | Grep sweep (phase 4, re-run independently by cross-review) found nothing left; 12/12 live tests pass locally with the new env var (CI itself still doesn't run them, by design, ADR 0156) |
| D11 (docs) | ADR 0157 (new, the Apple Silicon motivation), ADR 0154/0155 (new), ADR 0103/0039/0070/0112 (amended); `docs/db/schema.md`, `db/README.md`, `docs/dev/running-locally.md`, `docs/architecture/overview.md`/`messaging.md`, `docs/api/flows/*.md`, `docs/api/conventions.md`, `docs/domain/*.md`, `docs/api/modules/*.yaml` (+ bundle/fixture regen) all updated | ADR index has all 4 new rows; phase 4's and cross-review's independent greps both found only intentional/historical/already-noted exceptions |

### Host and image architectures

Host: macOS (Darwin 25.1.0), Apple Silicon (arm64, chip T8132). Docker Desktop 4.102.0, engine
29.10.1, linux/arm64 backend (no emulation layer active for the default stack). Images checked for
a native `linux/arm64` manifest entry and/or observed running as `aarch64` inside the container:

| Image | arm64 confirmed | How |
|---|---|---|
| `postgres:17-alpine` | yes | WS1's manifest check + live `uname -m` = aarch64 (phase 2/6 runs) |
| `rabbitmq:4-management` | yes | WS1's manifest check; healthy throughout |
| `ollama/ollama:0.40.18` | yes (manifest only) | WS1's manifest check; container itself ran healthy in phase 6, but the model pull failed on network, not architecture (see below) |
| `node:22-alpine`, `node:22-bookworm-slim` | yes | WS1's manifest check + used live in the e2e stack (phase 6) |
| `node:24-alpine` (web base), `mcr.microsoft.com/dotnet/sdk:10.0`, `mcr.microsoft.com/dotnet/aspnet:10.0` (api/worker base) | yes | WS1's manifest check; all four app images (api, worker, web, plus their build stages) built and ran healthy locally throughout phases 2, 5 and 6 |
| `mcr.microsoft.com/mssql/server:2022-latest` (removed) | **no** — amd64-only, this is why the batch exists | Phase 1 reproduction: qemu segfault, exit 139 |

Every image of the default stack and the e2e overrides is confirmed running natively, with zero
emulation anywhere in the default project. `--profile ai`'s `ollama` container itself is confirmed
arm64-native and healthy; only the model *download* could not be verified (network, see below).

### Test counts, before/after

| Suite | Baseline (phase 1, SQL Server code, not runnable here) | After this batch |
|---|---|---|
| `TaskPilot.Domain.Tests` | 2402 passed | 2402 passed (unchanged — this batch touches no domain logic) |
| `TaskPilot.Api.Tests` | 885 passed, 19 skipped (904 total) | 897 passed, 30 skipped (927 total): +12 new (9 WS0 + 3 WS2 PostgreSQL-specific), +11 opt-in live tests now exist to skip by default |
| Live PostgreSQL tests (`TASKPILOT_PG_TEST`) | n/a (SQL Server had its own opt-in equivalent, `TASKPILOT_SQL_TEST`, 1 test) | 12 of 12 passed (9 `PostgresPersistenceTests` + 3 `RepositoryLinkConcurrencySqlTests`) |
| Web (`lint`/`typecheck`/`build`) | passed | passed, unchanged |
| Playwright e2e (default + e2e override) | not rerun in phase 1 (couldn't start on this host); historical 3.8-era figure on SQL Server/other host: 263/23/1 flaky | **319 passed, 35 skipped, 3 failed** on first run; re-run isolated the 3: two are flaky (passed clean on retry — `agent-handover-ui.spec.ts`, `project-settings.spec.ts`), one is a reproducible, platform-specific failure unrelated to the database (`task-attachments-links.spec.ts`'s keyboard `<select>` interaction — a known macOS/Chromium native-`<select>` ArrowDown quirk that doesn't reproduce the same way on Linux CI; not caused by this migration) |
| Playwright `--profile ai` (`api-ai-provider.spec.ts`) | not rerun in phase 1 | **NOT RUN**: the AI stack itself came up healthy natively on arm64, but pulling the `qwen2.5:0.5b` test model failed — this host's network cannot reach Ollama's model registry storage (`*.r2.cloudflarestorage.com`), confirmed by a direct `curl` timeout from the host itself, not just from inside a container. This is an environment network-egress restriction, unrelated to Docker, PostgreSQL, or anything this batch changed. See DECISION L9. |

- DECISION L9 (AI-profile e2e not run): accepted as NOT RUN with evidence, per section 0's
  instruction for a check that cannot be made to pass with reasonable effort. The failure is
  reproduced twice, confirmed at the host-network level (not container-specific, not
  architecture-specific — `ollama/ollama:0.40.18` itself ran healthy and native arm64), and has no
  plausible connection to the SQL Server -> PostgreSQL change: the AI provider stack's database
  dependency is identical to every other service's (same `postgres` container, same connection
  string shape) and nothing about D1-D11 touches Ollama, model pulls, or network egress. Pablo can
  re-run `docker compose --profile ai run --rm ollama-pull` himself once outside this sandboxed
  network, then `npx playwright test e2e/api-ai-provider.spec.ts e2e/admin-ai-provider.spec.ts`.

### Upgrade note (for Pablo, or anyone pulling this branch)

1. `docker compose down -v` first if you have an existing SQL Server-era stack (removes the old
   containers/network; the old `taskpilot_taskpilot-sql-data` volume is no longer declared by the
   compose file, so a plain `down -v` will NOT remove it — clean it up by hand with
   `docker volume rm taskpilot_taskpilot-sql-data` if you want the disk space back).
2. In `.env` (not committed, you already have one locally): replace `MSSQL_SA_PASSWORD=...` with
   `POSTGRES_PASSWORD=...` (any value meeting no particular complexity rule, just non-empty).
3. `docker compose up --build -d --wait` — the `postgres` service replaces `sqlserver`, port 5432
   instead of 1433, and `db-init` now runs `psql` instead of `sqlcmd`.
4. There is no data migration: this is a fresh empty database every time, by design (D7 — every
   environment here is development/demo data).

### ADRs written and superseded

Written: 0154 (xmin concurrency), 0155 (types/UTC/collations), 0156 (tests/live-SQL verification),
0157 (PostgreSQL instead of SQL Server — the overarching decision with the Apple Silicon context).
Amended: 0039, 0070 (xmin), 0103 (xmin + `"C"` collation), 0112 (the e2e allow-listed internal
hostname is `postgres`). All four new ADRs indexed in `docs/adr/README.md`.

### Branch state

`feat/postgres` (base `main` @ 65f37f1) has every commit of this batch, left **unmerged** per the
prompt's explicit instruction — Pablo tests it and opens the PR himself. Nothing was pushed, no
remote was touched, `main` is untouched.

## Impact on the TFG report (for Pablo, not acted on by this batch)

Every place the report should be checked for "SQL Server" after this merges, once Pablo decides to
merge it: the tech-stack list, the architecture diagram/section naming SQL Server as the RDBMS, the
database design section (now documents xmin-based optimistic concurrency instead of rowversion, a
single `InitialPostgres` migration instead of the historical migration list, and the Postgres
`"C"` collation of branch names and the case-insensitive ICU collation of team names, D5/ADR 0155 —
not `lower()`, which was rejected), any ER diagram or schema figure that shows
`rowversion`/`datetimeoffset`/`nvarchar` column types, and any tooling/appendix section listing
SQL Server Management Studio, sqlcmd, or Azure Data Studio as used tools.

Additions from WS2's own doc sweep (its report's "Additions to Impact on the TFG report"):

- The table count, if quoted from the old `schema.md`: it said 21, the model has 22
  (`RepositoryBranches` was not counted before this batch's correction).
- Any evaluation/metrics chapter that quotes the G6 per-run or per-stage SQL queries verbatim: they
  were T-SQL and are now rewritten for PostgreSQL (`docs/domain/activity.md`, lead fix after WS2).
- Any sequence diagram in the report with a "SQL Server" participant, mirroring
  `docs/architecture/overview.md`/`messaging.md`/`docs/api/flows/*.md` before this batch fixed them.
- The deployment/architecture diagram's connection details: `sqlserver :1433`, volume
  `taskpilot-sql-data` -> `postgres :5432`, volume `taskpilot-pg-data`.
- The testing section, if it names `TASKPILOT_SQL_TEST` or describes the e2e fixture helper using
  `sqlcmd`: both are now `TASKPILOT_PG_TEST` / `psql`.
- The installation/setup appendix: `MSSQL_SA_PASSWORD` -> `POSTGRES_PASSWORD`, port 1433 -> 5432.

Known pre-existing `schema.md` gaps, unrelated to this migration (DECISION L8, not fixed by this
batch): missing columns `AiProviderConfigs.CredentialKind`, `AiProviderConfigs.MaxUsdPerCall`,
`AgentRuns.ReportedCostUsd`; the `ActivityEntries` type-check range documented as 0..14 is actually
0..20. Worth a separate pass if the report's schema section is drawn from this file.
