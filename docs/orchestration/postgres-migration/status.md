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
| 2 | Dispatch WS0 + WS1 in parallel; integrate WS0, then WS1; down -v; stack up on Postgres; db/init regenerated; build+test | in progress |
| 3 | Dispatch WS2 against the integrated branch with the stack running; integrate | not started |
| 4 | Lead checks (no SQL Server leftovers; ADR index; runtime-vs-contract parity = 69 ops) | not started |
| 5 | Cross-review (max 2 cycles) | not started |
| 6 | Verification on this host + final summary | not started |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| (filled as workers start) | | | | |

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

## Impact on the TFG report (for Pablo, not acted on by this batch)

Every place the report should be checked for "SQL Server" after this merges, once Pablo decides to
merge it: the tech-stack list, the architecture diagram/section naming SQL Server as the RDBMS, the
database design section (now documents xmin-based optimistic concurrency instead of rowversion, a
single `InitialPostgres` migration instead of the historical migration list, and the Postgres
`"C"` collation / lower() uniqueness notes from D5), any ER diagram or schema figure that shows
`rowversion`/`datetimeoffset`/`nvarchar` column types, and any tooling/appendix section listing
SQL Server Management Studio, sqlcmd, or Azure Data Studio as used tools. This list will be
finalized in phase 6 once WS0/WS1/WS2's reports name every doc they actually touched.
