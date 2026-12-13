# WS2 — Tests and docs (PostgreSQL migration)

Read first, in order: `docs/orchestration/postgres-migration/shared-rules.md` (section 0 + shared
rules), `docs/orchestration/postgres-migration/contract.md` (D1-D11), `docs/orchestration/postgres-migration/status.md`
(read the whole thing — it has WS0's and WS1's full history, the D5 audit table, the "Impact on the
TFG report" section, and several DECISION lines you build on), then this file.

The stack is already running on this branch (`feat/postgres`), on PostgreSQL, built from the
integrated WS0 (persistence) + WS1 (runtime/CI) work plus a few lead fixes. You can hit
`http://127.0.0.1:8080` (api), `http://127.0.0.1:3000` (web), and connect to
`Host=127.0.0.1;Port=5432;Database=taskpilot;Username=taskpilot;Password=<see .env>` directly. Do
not bring the stack down unless you need to (e.g. to test the init path from empty); if you do,
bring it back up the same way (`docker compose up --build -d --wait`, `.env` already has
`POSTGRES_PASSWORD` set) before finishing.

## Mission

Finish the loose ends WS0 and WS1 left you (both found and explicitly deferred to you), and do the
D11 documentation sweep: everything that still describes SQL Server, rowversion, sqlcmd or T-SQL in
a way that would mislead a reader of the current code.

## Owns (you may edit these; everyone else must route changes through you — though by now WS0/WS1
are finished and merged, so this is mostly about not conflicting with the lead's own doc edits)

- `src/TaskPilot.Api.Tests/Infrastructure/RepositoryLinkConcurrencySqlTests.cs` (finish what WS0
  started — see item 1 below)
- `web/e2e/support.ts`, `web/e2e/api-repository.spec.ts` (item 2 below — nobody else owns these)
- `docs/db/schema.md`, `db/README.md`, `docs/dev/running-locally.md`, `docs/architecture/overview.md`
  (item 3 below — the D11 doc sweep)
- `docs/adr/0156-*.md` (new ADR — pick a title, e.g. "0156-postgresql-live-tests-and-ci.md"; it's
  reserved for you, add its row to `docs/adr/README.md` yourself since by the time you run the lead
  has already added 0154/0155/0157)
- Your own report: `docs/orchestration/postgres-migration/ws2-report.md`

Do NOT touch: anything in `src/TaskPilot.Infrastructure.Impl/Persistence/**` beyond the one test
file above, `docker-compose*.yml`, `.env.example`, `.github/workflows/ci.yml`, ADRs 0103/0154/0155/0157
(already written/amended by WS0 and the lead).

## What to do

### 1. Finish `RepositoryLinkConcurrencySqlTests.cs`

WS0 already did a narrow mechanical port so the file compiles (`UseSqlServer`->`UseNpgsql`,
`SqlConnectionStringBuilder`->`NpgsqlConnectionStringBuilder`, `InitialCatalog`->`Database`). It
still FAILS if actually run live, because it calls
`migrator.MigrateAsync("RepositorySync")` then `migrator.MigrateAsync()` to prove a row survives a
schema change across a migration boundary — but `RepositorySync` no longer exists (there is only
`InitialPostgres` now, per D7). Finish the job:

- Per D10, rename the env var the whole file is gated on: `TASKPILOT_SQL_TEST` ->
  `TASKPILOT_PG_TEST`. WS0 already added a `PostgresFactAttribute` in the new
  `PostgresPersistenceTests.cs` (same directory) that reads `TASKPILOT_PG_TEST` — check whether you
  can just delete `LiveSqlFactAttribute` from this file and reuse that one (preferred, less
  duplication), or whether the two files' needs diverge enough to keep separate attributes. Your
  call, record it.
- Remove the `migrator.MigrateAsync("RepositorySync")` / `migrator.MigrateAsync()` round-trip — with
  one migration there's no "schema before this change" to go back to. Decide what this test should
  now actually prove: probably simplify to seed directly against the current (only) migration and
  keep testing the actual point of the test, which is D2's two-racing-writers-on-a-rowversion/xmin
  scenario for `RepositoryLink` specifically (its own version, not an aggregate root's — ADR 0103).
  If this test now substantially duplicates `PostgresPersistenceTests.cs`'s own live tests (which
  already cover general xmin concurrency), consider whether this file should keep testing something
  distinct (the migration-boundary angle is gone, but the "RepositoryLink has its own version,
  separate from Project's" angle is still worth a dedicated live test) — don't just delete it
  without replacing its actual coverage; `// DECISION:` either way.
- Replace any remaining SQL-Server-flavored text (error numbers, `SqlException`, connection string
  shape in comments) with the Postgres equivalents.
- Run it live against the running stack's Postgres (or your own ephemeral one) with
  `TASKPILOT_PG_TEST` set, and confirm it passes.

### 2. `web/e2e` fixes (nobody else owns these — found by WS1, assigned to you by the lead)

- `web/e2e/support.ts`: a `SQL_CONTAINER` constant defaults to `taskpilot-sqlserver-1` — change to
  `taskpilot-postgres-1` (matches the compose service name WS1 set). The function that forces a task
  to ToDo directly in the database for a test fixture shells out to `sqlcmd` — replace with `psql`
  run inside that container, something like
  `psql -v ON_ERROR_STOP=1 -U taskpilot -d taskpilot -c 'UPDATE tasks."TaskItems" SET "Status" = 1 WHERE "Id" = '"'"'<id>'"'"''`
  (quote carefully — the identifiers are case-sensitive and need double quotes, the whole statement
  needs single quotes for `-c`, and this nests inside your test runner's own shell quoting; the
  Postgres image's local socket needs no password for the `taskpilot` role from inside the
  container). Confirm whichever e2e spec exercises this (the F6 analyst regression, per WS1's
  report) actually runs and passes rather than skipping silently — this was WS1's specific warning:
  a wrong container name makes the test silently no-op instead of failing loudly.
- `web/e2e/api-repository.spec.ts`: hardcodes host `sqlserver` (used only with
  `E2E_GIT_FILTER=1`, to prove the Worker's address filter still refuses an internal compose
  hostname) — change to `postgres`, matching `docker-compose.e2e-git.yml`'s updated allow-list
  (WS1 already changed that file's `sqlserver`->`postgres`).
- Check `web/e2e/global-setup.ts` too, even though nobody specifically flagged it, since the lead's
  context list named it — confirm it has no SQL-Server-specific assumption (connection wait logic,
  container name, etc.).

### 3. D11 documentation sweep

- **`docs/db/schema.md`**: this is the big one. Translate every type in the conventions table and
  every entity's column list: `nvarchar(max)` -> `text`, `nvarchar(n)` -> `varchar(n)`,
  `datetimeoffset` (and `datetimeoffset(3)`) -> `timestamp(3) with time zone` (or just "timestamptz"
  if that reads better — match what ADR 0155 says), `decimal(p,s)` -> `numeric(p,s)`, `bit` ->
  `boolean`, `tinyint` -> `smallint`, `uniqueidentifier` -> `uuid`, `bigint`/`int` unchanged.
  `rowversion` (the `Version` shadow property, called out per-aggregate-root with "R" in the legend)
  -> describe it as the `xmin` system column, not a real stored column (ADR 0154) — update the
  legend text itself ("R = aggregate root (has `Version rowversion`)" -> "... (version from the
  system column `xmin`, ADR 0154)"). The `Teams.Name` row's "(default CI collation = case-insensitive)"
  -> "(nondeterministic ICU `case_insensitive` collation, ADR 0155)". The `RepositoryBranches.Name`
  row's "COLLATE Latin1_General_100_BIN2" -> "COLLATE \"C\"". The Mermaid ER diagram at the bottom
  (`nvarchar254 Email UK`, `rowversion Version`, `datetimeoffset CreatedAt`, etc.) needs the same type
  translations — go through it type by type, it's long but mechanical. Keep every column NAME,
  every FK/UQ/IX/CK annotation, and the 22-table count exactly as-is; only types/collation notes
  change.
- **`db/README.md`**: per WS0's and WS1's explicit notes — service name `postgres` (not `sqlserver`),
  `POSTGRES_PASSWORD` (not `MSSQL_SA_PASSWORD`), no `000-create-database.sql` step (deleted, D8:
  `POSTGRES_DB` creates it), the generation recipe's `sed -i` line doesn't work on macOS as written —
  use `perl -pi -e 's/^\xEF\xBB\xBF//; s/\r$//' ../db/init/010-schema.sql` instead (confirm this
  works for you, macOS `sed -i` needs an explicit empty-string argument `-i ''` as an alternative if
  you prefer that over perl), `db-init`'s `sqlcmd -b` flag has no Postgres equivalent needed since
  `psql -v ON_ERROR_STOP=1` already stops on error (don't describe a `-b`-equivalent that doesn't
  exist). Keep the "InitialCreate migration contains one hand-written FK" note but point at
  `InitialPostgres` instead (WS0 confirmed it's carried over).
- **`docs/architecture/overview.md`**: lines ~21, 33 (two Mermaid component diagrams:
  `SQL[(SQL Server / EF Core)]` / `SQL[(SQL Server)]` -> `SQL[(PostgreSQL / EF Core)]` /
  `SQL[(PostgreSQL)]`), line 7's prose ("the EF Core SQL Server provider" -> "the EF Core Npgsql
  provider"), line 52 (`sqlserver` service name in the compose service list -> `postgres`), line 58
  (`Api --> SQL[(sqlserver :1433)]` -> `Api --> SQL[(postgres :5432)]`), line 69 ("SQL Server uses a
  persistent `taskpilot-sql-data` volume. db-init waits for SQL Server health..." -> the Postgres
  equivalent, volume `taskpilot-pg-data` per WS1), and the three sequence-diagram `participant DB as
  SQL Server` lines (~85, 108, 230) -> `participant DB as PostgreSQL`.
- **`docs/dev/running-locally.md`**: line ~102's service table row `| SQL Server | localhost:1433 |`
  -> `| PostgreSQL | localhost:5432 |`; line ~150's "Without Docker" section ("Install .NET 10,
  Node.js 24, SQL Server, and RabbitMQ. Apply `db/init/*.sql` to the local SQL Server...") -> swap
  SQL Server for PostgreSQL, and update the install instruction if the local-Postgres setup differs
  meaningfully (e.g. `psql` vs `sqlcmd` to apply the init scripts); line ~172's troubleshooting line
  `docker compose logs db-init sqlserver` -> `docker compose logs db-init postgres`; also check the
  nearby "If bootstrap credentials need to change... existing SQL data keeps..." line for any other
  SQL-Server-flavored wording.
- Re-run the lead's grep sweep yourself over the doc directories you own (`docs/dev`,
  `docs/architecture`, `docs/db`, `db/`) for `SqlServer|SqlClient|sqlcmd|mssql|rowversion|nvarchar|datetimeoffset|MSSQL_`
  once you're done, to confirm you got everything the contract's phase-4 lead check will later
  re-verify.

### 4. ADR 0156

Write it for whatever you actually changed under D10/D11 that isn't already covered by 0154/0155/0157:
the live-test env var rename (`TASKPILOT_SQL_TEST` -> `TASKPILOT_PG_TEST`), the
`RepositoryLinkConcurrencySqlTests.cs` rework, and the `web/e2e` fixes. Keep it focused on your own
area — don't restate 0154/0155/0157's content, reference them.

### 5. Report

Follow `shared-rules.md`'s format. Include your own addition to the "Impact on the TFG report" list
in status.md if your doc sweep finds anything the lead's draft list missed (database design section,
ER diagram, tooling appendix, etc.) — append it as a note in your report rather than editing
status.md directly (the lead will fold it in at phase 6).

## Verification

From `src/`: `~/.dotnet/dotnet build TaskPilot.slnx -c Release`, `~/.dotnet/dotnet format
TaskPilot.slnx --verify-no-changes`, `~/.dotnet/dotnet test TaskPilot.slnx -c Release`, plus the
live test with `TASKPILOT_PG_TEST=Host=127.0.0.1;Port=5432;Database=taskpilot;Username=taskpilot;Password=<.env value>`
set, confirming `RepositoryLinkConcurrencySqlTests` (and `PostgresPersistenceTests` if you touch it)
pass. From `web/`: `npm run lint`, `npm run typecheck`, `npm run build`. If you can run the specific
e2e specs you touched against the running stack (`npx playwright test web/e2e/api-repository.spec.ts`
and whichever spec exercises `forceTaskToToDoInDatabase`), do so and report the result; if not,
explain what's missing (e.g. the e2e override wasn't applied) rather than skipping silently.
