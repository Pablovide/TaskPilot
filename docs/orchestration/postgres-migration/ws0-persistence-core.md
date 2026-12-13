# WS0 — Persistence core (PostgreSQL migration)

Read first, in order: `docs/orchestration/postgres-migration/shared-rules.md` (section 0 + shared
rules — this governs everything below), `docs/orchestration/postgres-migration/contract.md` (D1-D11,
the fixed decisions and the lead's concrete inventory), then this file.

Also read before writing anything: AGENTS.md; `docs/db/schema.md`; ADRs 0039, 0049, 0070, 0103 (the
ones your area touches most); the code listed under "Owns" below, read in full before editing.

## Mission

Port the EF Core persistence layer from SQL Server/Npgsql... no — from SQL Server to PostgreSQL via
Npgsql, implementing D1-D7 of the contract. You are the critical path: WS1 (runtime/CI) and WS2
(tests/docs) both build on your migration and your model.

## Owns (you may edit these; everyone else must route changes through you)

- `src/Directory.Packages.props` (package swap: add `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.4,
  remove `Microsoft.EntityFrameworkCore.SqlServer` and the `Microsoft.Data.SqlClient` transitive
  pins `System.Security.Cryptography.Pkcs` / `Microsoft.Bcl.Cryptography` if no longer needed —
  verify with a clean `dotnet restore` after removing SqlServer, don't just delete blindly)
- `src/*/packages.lock.json` (regenerate with `dotnet restore --force-evaluate`)
- `src/TaskPilot.Infrastructure.Impl/InfrastructureServiceCollectionExtensions.cs` (the
  `UseSqlServer` -> `UseNpgsql` DI registration point only)
- `src/TaskPilot.Infrastructure.Impl/Persistence/TaskPilotDbContextFactory.cs` (the design-time
  factory's `UseSqlServer` -> `UseNpgsql`)
- `src/TaskPilot.Infrastructure.Impl/Persistence/Conventions/**` (AggregateRootConvention — D2;
  ModelConfigurationBuilderExtensions — D3 type mapping, D4 UTC converter; the other convention
  files only if D2-D5 require it)
- `src/TaskPilot.Infrastructure.Impl/Persistence/Configurations/**` (all 20 files — D3 type/filter/
  collation conversions, D5 case-sensitivity fixes)
- `src/TaskPilot.Infrastructure.Impl/Persistence/EfUnitOfWork.cs` (D2 version widen/narrow, D6
  unique-violation detection)
- `src/TaskPilot.Infrastructure.Impl/Queries/TaskReadStore.cs`,
  `src/TaskPilot.Infrastructure.Impl/Queries/BoardReadStore.cs`, and any other `*ReadStore.cs` that
  decodes `VersionBytes` (D2)
- `src/TaskPilot.Infrastructure.Impl/Persistence/Migrations/**` (delete the 10 SQL Server
  migrations + model snapshot, D7; add the new `InitialPostgres` migration)
- `db/init/010-schema.sql` (regenerate for Postgres once your migration is final — D8; WS1 owns
  `000-create-database.sql` and `090-dev-seed.sql` and the `db-init` service itself, but the
  generated schema script's content is yours since it comes straight from your migration)
- Any domain value object you touch for D5 (e.g. `TeamName.cs`) — this crosses into
  `TaskPilot.Domain.Contracts`, which is otherwise nobody's declared owner in this batch; you may
  edit it for the D5 fix specifically, nothing else
- Your own tests under `src/TaskPilot.Domain.Tests/**` and `src/TaskPilot.Api.Tests/Infrastructure/**`
  (except `RepositoryLinkConcurrencySqlTests.cs`, which is WS2's — you may need to read it to
  understand the existing D2 test pattern, but don't edit it)
- `docs/adr/0154-*.md`, `docs/adr/0155-*.md` (two new/amended ADRs; pick titles, e.g.
  "0154-postgresql-xmin-concurrency.md" and "0155-postgresql-types-and-collations.md", or fold into
  one if that reads better — your call, record it)

Do NOT touch: `docker-compose*.yml`, `.env.example`, `.github/workflows/ci.yml`,
`db/init/000-create-database.sql`, `db/init/090-dev-seed.sql` (WS1); `docs/dev/running-locally.md`,
`docs/db/schema.md`, `db/README.md`, `README.md`, `docs/architecture/overview.md`,
`RepositoryLinkConcurrencySqlTests.cs` (WS2); the lead-only files listed in shared-rules.md.

## What to do

1. **D1 — provider swap.** Swap the package and the two `UseSqlServer` call sites to
   `UseNpgsql(connectionString, o => o.MigrationsHistoryTable("__EFMigrationsHistory"))` (match
   today's history table name so WS1's `db-init` doesn't need a different name). Keep schemas and
   PascalCase table/column names exactly as today — no snake_case naming convention.

2. **D2 — xmin concurrency.** In `AggregateRootConvention.cs`, replace the shadow `byte[] Version`
   rowversion (`ValueGenerated.OnAddOrUpdate`, `IsConcurrencyToken`) with a shadow `uint Version`
   property configured with `.IsRowVersion()` (Npgsql's xmin support — confirm the exact EF/Npgsql
   API surface for 10.0.4; it may be `.IsRowVersion()` directly on a `uint`/`uint?` shadow property,
   which Npgsql recognizes as the system `xmin` column without a real column being created). Do the
   same for `RepositoryLinkConfiguration.cs`'s own version property (ADR 0103 — it does not share the
   aggregate root's version).

   In `EfUnitOfWork.cs`: `GetLoadedVersion` currently returns the `OriginalValue` of an 8-byte
   `byte[]` read big-endian as `long`. Change the shadow property type to `uint` and widen to `long`
   (a `uint` always fits in `long` with no sign issues). The `SaveChangesAsync(aggregate,
   expectedVersion)` overload currently writes an 8-byte big-endian `byte[]` as `OriginalValue`;
   change it to narrow the incoming `long expectedVersion` to `uint` (checked — it always came from
   a prior `GetLoadedVersion` call in the same process, so this should never throw, but let it throw
   loudly if it ever doesn't rather than swallowing silently) and set that as the `uint`
   `OriginalValue`. The public `IOptimisticUnitOfWork` interface keeps its `long` shape per the
   contract's lead note — don't change its signature unless you find you truly cannot avoid it (if
   so, `// DECISION:` + report, and list it under "Requests for changes outside owned files" since
   the interface itself may live outside your owned files — check where `IOptimisticUnitOfWork` is
   declared first).

   Update `TaskReadStore.cs` and `BoardReadStore.cs` (and grep for any other `VersionBytes` /
   `ReadInt64BigEndian` site): `EF.Property<byte[]>(task, "Version")` becomes
   `EF.Property<uint>(task, "Version")` (or however the shadow type ends up), and the decode becomes
   a direct widen to `long` instead of `BinaryPrimitives.ReadInt64BigEndian`. Keep the public read
   model's `version` field typed exactly as it is today (verify against
   `docs/api/openapi.yaml` / the contract bundle — don't change the wire type).

   Test each required rule from the contract: stale `If-Match` -> 412; two concurrent writers on the
   same aggregate -> exactly one wins (there should already be a pattern for this — check
   `DetachedAggregateUpdateTests.cs` and any existing concurrency test for the shape to follow, and
   see what `RepositoryLinkConcurrencySqlTests.cs` tests live-SQL side so you understand what WS2
   will need from you); a write to a child entity still bumps the root's version (find out today how
   that's guaranteed — likely "every command sets `UpdatedAt`, forcing `Modified`" per the comment in
   `EfUnitOfWork.cs` — confirm this still holds with `xmin`, since xmin bumps on ANY UPDATE to that
   row, which should make this even more automatic than SQL Server's explicit rowversion column, but
   verify and don't just assume); the ADR 0070 atomic port behaves the same.

3. **D3 — types and SQL.** `ModelConfigurationBuilderExtensions.cs`: `datetimeoffset(3)` ->
   `timestamp with time zone` (Postgres has no sub-millisecond precision parameter on the type name
   in the same way — check what HaveColumnType needs, or whether omitting precision and relying on
   Npgsql's default `timestamptz` mapping is correct; your call, record if non-obvious).
   `ChangeProposalConfiguration.cs` (5 columns) and `StageExecutionConfiguration.cs` (1 column):
   `nvarchar(max)` -> `text`. `AgentRunConfiguration.cs`'s `HasFilter("[Status] IN (0, 1)")` ->
   Postgres quoting, `"Status" IN (0, 1)` (verify the exact enum values still match; don't
   hardcode blind — read `AgentRunStatus` to get `Queued`/`Running` values right, matching what's
   already there). `RepositoryLinkConfiguration.cs`'s `UseCollation("Latin1_General_100_BIN2")` on
   `RepositoryBranch.Name` -> `UseCollation("C")` (deterministic, case-sensitive/ordinal — same
   behavioural intent as today, not a D5 case per the contract's lead note). Keep `decimal(18,6)` as
   `numeric(18,6)` wherever it appears (confirm current `HasColumnType`/`HasPrecision` usage for the
   cost column(s) — search beyond the migrations, e.g. `ActivityEntry.EstimatedCostUsd`). Re-grep
   `HasColumnType`, `HasFilter`, `UseCollation`, `HasDefaultValueSql`, `HasComputedColumnSql`,
   `FromSql`, `ExecuteSql`, `SqlQuery` across all of `Infrastructure.Impl` after your edits to confirm
   nothing SQL-Server-specific remains (the lead's phase-1 inventory in contract.md found none of the
   last four, but re-check).

4. **D4 — UTC.** Add a value converter (likely in `ModelConfigurationBuilderExtensions.cs`, applied
   model-wide to every `DateTimeOffset` property, or per-property if a model-wide converter conflicts
   with existing per-property configs — check `RepositoryLink.LastSyncedAt` etc. for anything that
   already has a custom conversion) that calls `.ToUniversalTime()` on write. Confirm the domain's
   clocks already produce UTC values (search for `DateTimeOffset.UtcNow` vs `DateTimeOffset.Now` —
   if anything uses local time, that's a pre-existing bug this migration surfaces; fix it minimally
   and note it as a DECISION, don't scope-creep beyond what's needed to satisfy D4). List in your
   report every existing test that asserted a non-UTC offset and how you updated it.

5. **D5 — case sensitivity.** The contract's lead note already found: `Users.EmailKey` safe
   (domain-normalised), `Projects.KeyKey` safe (uppercase-only by construction),
   `RepositoryBranch.Name` unaffected (deliberately case-sensitive both before and after). The one
   confirmed gap: `Teams.NameKey` / `TeamName` — `TeamName.Create` only trims, doesn't lowercase, and
   SQL Server's default collation made the unique index case-insensitive. Pick the smallest fix
   (domain normalization in `TeamName.cs` matching `Email`'s pattern, OR a functional unique index on
   `lower("Name")` via `HasIndex(...).HasFilter(...)` / raw index SQL in the migration — Npgsql/EF
   Core may need a raw-SQL index for a functional index since fluent API doesn't have first-class
   `lower()` index support; check what's available for EF Core 10 + Npgsql 10.0.4 before deciding)
   and write a `// DECISION:` explaining the choice. Before you finish, also explicitly check
   `DisplayName` (user — any lookup, not just uniqueness?) and `RepositoryUrl` for case-insensitive
   *lookups* in services/queries (not just unique indexes) that might rely on collation — if you find
   any, record them in status.md-style detail in your report even if you conclude no fix is needed
   (e.g. "DisplayName has no uniqueness or lookup-by-value anywhere, confirmed by grep — no D5 impact").
   Write one test per item you actually change (e.g. a duplicate team name differing only in case is
   still refused).

6. **D6 — unique violation detection.** `EfUnitOfWork.IsUniqueViolation`: replace
   `ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 }` with
   `ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation }`
   (23505). Same mapping to `ConcurrencyErrors.PreconditionFailed` as today — don't change the
   Result/error shape.

7. **D7 — single migration.** Delete all 10 existing migrations plus
   `TaskPilotDbContextModelSnapshot.cs` under `Persistence/Migrations/`. Generate one new migration
   named `InitialPostgres` (`dotnet ef migrations add InitialPostgres --project
   TaskPilot.Infrastructure.Impl` from `src/`, against your now-Npgsql-configured design-time
   factory) that creates the full current model from nothing. Regenerate
   `db/init/010-schema.sql` with `dotnet ef migrations script --idempotent --project
   TaskPilot.Infrastructure.Impl -o ../db/init/010-schema.sql` (strip BOM/CRLF per the existing
   `db/README.md` recipe, adapted — WS1 will update that recipe's prose for Postgres, but you
   generate the actual file since it must match your final migration).

8. **Report.** Follow `shared-rules.md`'s report format exactly. In particular: every D-id you
   implemented, every test you added (file + test name), every ADR number you wrote/amended,
   the exact `// DECISION:` lines you left in code (file:line + one-sentence reason each), and any
   request for a change outside your owned files (e.g. if `IOptimisticUnitOfWork`'s interface needs
   a signature change, or if `Email.cs`/`TeamName.cs` turn out to sit in a file WS1/WS2 also need —
   they don't, based on the lead's inventory, but say so explicitly if you find otherwise).

## Verification

Run every command in shared-rules.md's "Commands that must pass in your worktree" section (backend
only — you don't own any web files, but if your migration changes nothing web-visible you can skip
the web commands and say so in your report). Additionally: `dotnet ef migrations script
--idempotent` must succeed without error (this IS part of your deliverable, not just a check), and
you should sanity-check the generated `db/init/010-schema.sql` is non-empty, has no BOM, and no
CRLF line endings (matching today's convention — `file db/init/010-schema.sql` or similar).

You do not have a running Postgres container to test migrations against live — that's fine, the
lead brings up the integrated stack in phase 2 after merging you and WS1 together and will report
back if anything in your migration fails against a real Postgres. Your own verification is
build+format+unit/integration test green plus `dotnet ef migrations script` succeeding offline.
