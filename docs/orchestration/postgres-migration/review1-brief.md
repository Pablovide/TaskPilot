# Cross-review 1 — PostgreSQL migration (read-only)

You are a read-only reviewer of the TaskPilot "PostgreSQL migration" batch, branch `feat/postgres`.
Pablo (the repo owner) is NOT available — do not ask him anything. Read code and docs, run
read-only verification commands (build, test, grep, `docker compose` inspection), and produce a
findings report. Do NOT edit any file, do NOT commit anything, do NOT touch Docker resources
beyond inspecting them (no `down -v`, no `up` that changes state the lead still needs — read-only
`docker compose ps`/`logs`/`exec ... SELECT` is fine, but ask nothing destructive).

Read first: `docs/orchestration/postgres-migration/contract.md` (D1-D11),
`docs/orchestration/postgres-migration/status.md` (the full history — WS0/WS1/WS2 reports
summarized, the D5 audit table, every DECISION line), and the three workstream reports
(`ws0-report.md`, `ws1-report.md`, `ws2-report.md`) in the same directory.

## What to check (five areas, in order of priority)

### (a) D2 — concurrency, every aggregate root and RepositoryLink

- Read `src/TaskPilot.Infrastructure.Impl/Persistence/Conventions/AggregateRootConvention.cs` and
  confirm every aggregate root (grep for `: AggregateRoot<` across `TaskPilot.Domain.Contracts`)
  gets the shadow `uint Version` concurrency token mapped to `xmin`.
- Read `src/TaskPilot.Infrastructure.Impl/Persistence/Configurations/Projects/RepositoryLinkConfiguration.cs`
  and confirm `RepositoryLink` has its OWN version (not sharing the Project's), per ADR 0103/0154.
- Read `src/TaskPilot.Infrastructure.Impl/Persistence/EfUnitOfWork.cs`: confirm `GetLoadedVersion`
  widens `uint`->`long` correctly, `SaveChangesAsync(aggregate, expectedVersion)` narrows
  `long`->`uint` with a checked cast (not an unchecked one that could silently wrap), and
  `IsUniqueViolation` checks `PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }`.
- Confirm "a write to a child entity still bumps the root's version" actually holds: find where
  task commands set `UpdatedAt` on the aggregate root (this is what the comments claim makes EF see
  the root as Modified so its row gets an UPDATE, which under `xmin` always produces a new version
  — unlike the old SQL Server `rowversion`, this doesn't need an explicit touch mechanism IF the
  root row is always rewritten; check whether there is any code path where a CHILD entity changes
  but the root is NOT written, which would mean the root's `xmin` does NOT change — if you find such
  a path, it's a correctness gap, not just a style note).
- Run the live tests: `~/.dotnet/dotnet test TaskPilot.slnx -c Release --filter Category=LiveSql`
  with `TASKPILOT_PG_TEST=Host=127.0.0.1;Port=5432;Database=taskpilot;Username=taskpilot;Password=<read .env>`
  set (the stack should already be running; if not, `docker compose up --build -d --wait` from the
  repo root first, `PATH="$HOME/.docker/bin:$PATH"` prefixed if `docker` isn't resolvable). Confirm
  all pass, including `OfManySimultaneousWritersExactlyOneWins` (8 concurrent writers) and the
  `RepositoryLinkConcurrencySqlTests` file (separate version from the project's).
- Check the ADR 0070 "atomic optimistic concurrency port" is still honored — read ADR 0070 and the
  code path it describes, confirm nothing about the atomicity guarantee changed by the xmin port.

### (b) D4 — every DateTimeOffset path is UTC

- Read `src/TaskPilot.Infrastructure.Impl/Persistence/Conventions/UtcDateTimeOffsetConverter.cs`
  and `ModelConfigurationBuilderExtensions.cs`: confirm the converter is applied model-wide (every
  `DateTimeOffset` property), not just some.
- Grep the Domain and Infrastructure projects for `DateTimeOffset.Now` (not `.UtcNow`) — any hit is
  a bug this migration should have caught (Npgsql would reject a non-UTC value at write time).
- Confirm the one documented behavior change (`RepositoryBranch.LastCommitAt` reads back in UTC
  instead of the committer's original offset) is actually limited to that one case, not broader.

### (c) D5 — the case-sensitivity audit is complete

- Re-derive the audit yourself: grep `Persistence/Configurations/**` for every `HasIndex(...).IsUnique()`
  and cross-check each against the table in `status.md`'s "D5 case-sensitivity audit" section. Is
  anything unique-indexed that the table doesn't mention?
- Also check for case-insensitive LOOKUPS that aren't unique-index-backed (a query that does
  case-insensitive matching some other way) — the audit focused on indexes; a lookup without an
  index backing it would be a gap the audit might have missed.
- Confirm the live test `TeamNamesAreUniqueUnderACaseInsensitiveCollation` (or its equivalent) and
  `ATeamNameThatDiffersOnlyInCaseIsTaken` actually exercise the ICU collation, not just unit-test
  the C# code path with an in-memory/mocked provider.

### (d) The init/migration path from an empty volume

- `docker compose down -v` (this DOES reset the database — confirm with the lead first by checking
  `status.md` for whether phase 6 verification already needs a fresh run anyway; if the stack is
  mid-use for something else, use `docker compose exec postgres psql ...` read-only inspection
  instead and skip the destructive part, noting why in your report) then
  `docker compose up --build -d --wait`. Confirm `db-init` exits 0, all services reach healthy, and
  `psql -U taskpilot -d taskpilot -c '\dt identity.*; \dt projects.*; \dt tasks.*; \dt agents.*'`
  shows all 22 tables. Confirm login against the bootstrap admin
  (`admin@taskpilot.local`/`ChangeMe_Admin!Passw0rd` or whatever `.env` has) returns 200.
- If you skip the destructive `down -v` for the reason above, say so explicitly and rely on the
  lead's own phase-2 verification (already recorded in `status.md`) instead — don't silently skip.

### (e) No SQL Server leftover

- Re-run the lead's own grep sweep (documented in `status.md` under phase 4) yourself, independently,
  over `src/`, `docker-compose*.yml`, `.github/`, `db/`, `docs/dev`, `docs/architecture`, `docs/db`,
  `README.md`: `SqlServer|SqlClient|sqlcmd|mssql|rowversion|nvarchar|datetimeoffset|MSSQL_`
  (case-insensitive; filter out normal C# `DateTimeOffset` identifier usage and legitimate Npgsql
  API names like `IsRowVersion()`/`rowVersion: true`, which are correct even on Postgres). Flag
  anything the lead's sweep might have missed.

## Report

Write `docs/orchestration/postgres-migration/review1.md` (committed) with one finding per item,
each as: file:line, what's wrong (or "no finding" if clean), severity (blocking / non-blocking /
nitpick), and a suggested fix. End with a one-line verdict per area (a)-(e): CLEAN or N findings.
Do not fix anything yourself — the lead triages and fixes or accepts each finding with a reason.
