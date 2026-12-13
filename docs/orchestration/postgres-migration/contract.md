# PostgreSQL migration contract (verbatim section 2 of the lead prompt, plus lead amendments)

ADR numbers 0154+ were free when this batch started (last existing ADR: 0153). No shift needed.

D1  Provider. EF Core with Npgsql. `UseNpgsql(connectionString, o => o.MigrationsHistoryTable(...))`
    in both registration points; the four schemas (identity, projects, tasks, agents) and every
    table/column NAME stay as today (PascalCase, quoted by Npgsql). No snake_case convention.

D2  Optimistic concurrency. The shadow `byte[] Version` rowversion is replaced by Postgres' `xmin`
    system column through Npgsql's row version support (a shadow `uint` property named `Version`
    configured with `IsRowVersion()`), for every aggregate root (AggregateRootConvention) and for
    RepositoryLink. Rules that must keep holding, each covered by a test: a stale `If-Match` is
    412; two concurrent writers on the same aggregate -> exactly one wins; a write to a child
    entity of an aggregate still changes the root's version (check how the code guarantees this
    today and keep it, e.g. the root row is always updated); the atomic port of ADR 0070 behaves
    the same. The contract version (ETag and the `version` field of the read models) becomes the
    `xmin` value as a number; it stays an opaque positive integer for clients (DECISION: no
    contract change; the docs say the value is opaque and only compared for equality). Update
    TaskReadStore, BoardReadStore and every other place that decodes `VersionBytes`.

    Lead note (phase 1 inventory): `IOptimisticUnitOfWork.GetLoadedVersion` / `SaveChangesAsync(aggregate,
    expectedVersion)` both use `long` today (`EfUnitOfWork.cs`, `BinaryPrimitives.*Int64BigEndian` over an
    8-byte shadow `byte[] Version`). Postgres `xmin` is a 32-bit unsigned column. WS0's smallest-change path:
    keep the public `long` shape of `IOptimisticUnitOfWork` and `VersionBytes`/`TaskReadStore`/`BoardReadStore`
    unchanged in type; widen the stored `uint` to `long` on read (always non-negative) and narrow `long` to
    `uint` on write (checked cast; the value always came from a prior read in the same process). No contract
    or interface signature changes needed. If WS0 finds this unworkable, it documents why with a `// DECISION:`
    and in its report instead of silently guessing.

D3  Types and SQL. `nvarchar(max)` -> `text`; `nvarchar(n)` -> `varchar(n)` (or let HasMaxLength
    produce it); `datetimeoffset` -> `timestamp with time zone`; decimals keep their precision
    (`numeric(18,6)`); `[Status] IN (...)` filters rewritten with Postgres quoting
    (`"Status" IN (...)`); the `Latin1_General_100_BIN2` collation -> the deterministic `"C"`
    collation (branch names stay case-sensitive and ordinal). Grep the whole Infrastructure project
    for `HasColumnType`, `HasFilter`, `UseCollation`, `HasDefaultValueSql`, `HasComputedColumnSql`,
    `FromSql`, `ExecuteSql`, `SqlQuery` and convert each one.

    Lead note: the real inventory in `Persistence/Configurations/**` (migrations excluded, they are
    deleted by D7) is smaller than the prompt's rough estimate: `ChangeProposalConfiguration.cs` (5x
    `nvarchar(max)`), `StageExecutionConfiguration.cs` (1x `nvarchar(max)`), `AgentRunConfiguration.cs`
    (1x `HasFilter`), `RepositoryLinkConfiguration.cs` (1x `UseCollation` on `RepositoryBranch.Name`,
    ADR 0103). `ModelConfigurationBuilderExtensions.cs` has the one global `datetimeoffset(3)` mapping.
    No `HasDefaultValueSql`, `HasComputedColumnSql`, `FromSql`, `ExecuteSql` or `SqlQuery` found anywhere
    in Infrastructure.Impl or Api as of this inventory; WS0 re-greps after its own edits to be sure.

D4  Time. Npgsql only writes `DateTimeOffset` with offset 0. Every value written to the database
    is UTC: add a value converter in the model convention that calls `ToUniversalTime()` on write,
    and keep the domain clocks in UTC. Values read back are UTC; tests that compare offsets are
    updated only where they asserted a non-UTC offset (listed in the report).

D5  Case sensitivity. SQL Server's default collation is case-insensitive; Postgres is not. Audit
    every unique index and every lookup by a human-entered string (user email — already
    normalised —, user name, team name, project name and key, repository URL, any other) and
    write in status.md which ones relied on case-insensitive comparison. For each one keep the
    current behaviour with the smallest change: prefer normalising in the domain/value object (as
    Email already does) or a functional unique index on `lower(...)`; a nondeterministic ICU
    collation only if neither fits (DECISION). A test per item proves the old behaviour (e.g. a
    duplicate that differs only in case is still refused, login with different case still works).

    Lead note (phase 1 audit, starting point for WS0 — WS0 confirms/extends and records the final
    list in status.md per the shared rule): unique indexes found in `Persistence/Configurations/**`:
    `Users.EmailKey` (shared column with the `Email` complex property — already lowercased by
    `Email.Create`, so SAFE, no change needed, D5 already satisfied by the domain), `Teams.NameKey`
    (shares column with `Team.Name`; `TeamName.Create` only trims, does NOT lowercase — RELIED ON
    SQL Server's collation, needs a fix), `Projects.KeyKey` (shares column with `Project.Key`;
    `ProjectKey.Create` rejects anything but uppercase ASCII letters — SAFE, already case-normal,
    no change needed), `RepositoryLinks.ProjectId` (not a string, not a D5 case), `TaskItems`
    `(ProjectId, Number)` (not a string), `RefinementRounds` `(TaskItemId, RoundNumber)` (not a
    string), `TaskLinks` `(SourceTaskId, TargetTaskId, LinkType)` (not a string),
    `ChangeProposals.AgentRunId` (not a string), `AgentRunConfiguration`'s partial unique filter (not
    a string lookup). `RepositoryBranch.Name` (owned, inside `RepositoryLinks`) is the one place that
    was DELIBERATELY case-sensitive on SQL Server via a binary collation (ADR 0103) — D3 converts it
    to Postgres' deterministic `"C"` collation, which is also case-sensitive/ordinal, so behaviour is
    unchanged, not a D5 fix. WS0 also checks `DisplayName` (user) and `RepositoryUrl` for any
    case-insensitive *lookup* (not just unique index) in queries/services. The one confirmed fix
    needed is `TeamName`: WS0 picks and records the smallest-change approach (domain lowering vs.
    functional index) with a DECISION line and a test proving a same-team-different-case name is
    still refused.

D6  Unique violation. `EfUnitOfWork` detects `PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }`
    (23505) instead of 2601/2627; same mapping to the domain error as today.

D7  Migrations. The 10 SQL Server migrations and the model snapshot are deleted and replaced by
    one migration `InitialPostgres` that creates the current model (DECISION: no data migration —
    every environment is development/demo; `docker compose down -v` is the documented upgrade
    path). The migration list in docs is updated and the old list kept as history in the ADR.

    Lead note: the 10 migrations to delete are `InitialCreate`, `AgentRunStateMachine`,
    `ActivityTypeAppend`, `ActivityModelAndCost`, `RepositorySync`, `RepositorySyncConcurrency`,
    `AnalystRuntime`, `AgentPipeline`, `PostFixes`, `ClaudeCodeProvider` plus
    `TaskPilotDbContextModelSnapshot.cs`, all under
    `src/TaskPilot.Infrastructure.Impl/Persistence/Migrations/`.

D8  Database initialisation. Keep the existing pattern: `db/init/010-schema.sql` is generated with
    `dotnet ef migrations script --idempotent` for Postgres (never hand-edited);
    `000-create-database.sql` is removed if the database is created by `POSTGRES_DB`;
    `090-dev-seed.sql` keeps its meaning (no reference data) in Postgres syntax. The `db-init`
    service uses the same Postgres image and `psql -v ON_ERROR_STOP=1` over db/init in order.
    Bootstrap admin and demo seeding (ADR 0049) unchanged.

D9  Compose and environment. Service `postgres` with image `postgres:17-alpine` (multi-arch, runs
    natively on arm64), `POSTGRES_DB=taskpilot`, `POSTGRES_USER=taskpilot`, password from
    `POSTGRES_PASSWORD` in .env (replaces `MSSQL_SA_PASSWORD` in .env.example and every override),
    named volume, healthcheck `pg_isready`, port published only on `127.0.0.1:5432`. api and worker
    get `ConnectionStrings__TaskPilot=Host=postgres;Port=5432;Database=taskpilot;Username=taskpilot;Password=${POSTGRES_PASSWORD}`
    and depend on postgres healthy + db-init completed, as today. Every image of the default
    stack, of `--profile ai` and of the e2e overrides must run on linux/arm64 without emulation
    (check each image's manifest; record the result).

    Lead note: `docker-compose.e2e-git.yml` currently appends `sqlserver` to the Git allow-list test
    (it resolves on the compose network and must still be refused by the address filter); it becomes
    `postgres`. The images already confirmed arm64-native on this host: `rabbitmq:4-management`,
    `ollama/ollama:0.40.18`, `node:22-alpine`, `node:22-bookworm-slim` (used unmodified; Docker Desktop
    here is already linux/arm64). `mcr.microsoft.com/mssql/server:2022-latest` is confirmed amd64-only
    (single-platform manifest, no arm64 variant) and segfaults under qemu on this host (exit 139) —
    this is the reproduced baseline evidence for the whole batch. WS1 checks `postgres:17-alpine`'s
    manifest for an arm64 variant before relying on it.

D10 CI. `.github/workflows/ci.yml`: every SQL Server reference replaced; e2e jobs green on the
    Postgres stack. The opt-in live SQL tests use `TASKPILOT_PG_TEST` (a Postgres connection
    string) instead of `TASKPILOT_SQL_TEST`, with `NpgsqlConnectionStringBuilder`.

    Lead note: CI currently has no `TASKPILOT_SQL_TEST`/live-SQL step at all (it's opt-in, developer-only,
    not wired into any CI job) — nothing to change there beyond the two `docker compose ... up` lines that
    name `sqlserver` explicitly (line ~135, the `--profile ai` job) and any env var renames.
    `RepositoryLinkConcurrencySqlTests.cs` (the only `[Trait("Category","LiveSql")]` file) is WS2's.

D11 Docs. New ADR "PostgreSQL instead of SQL Server" (context: Apple Silicon host, consequences:
    xmin, collations, UTC, single initial migration) that supersedes the database choice wherever
    it was recorded; ADR 0039/0070 amended for xmin; docs/db/schema.md (types, version column,
    22 tables), db/README.md, docs/dev/running-locally.md (services, URLs, ports, reset,
    troubleshooting, "without Docker" section), README.md, docs/architecture/overview.md and any
    other doc the grep finds. A short "Impact on the TFG report" section in status.md listing
    every place where the report says SQL Server (stack, architecture, database design, ER
    figure, tools) so Pablo can update it.

    Lead note: other ADRs found mentioning SQL Server/rowversion/sqlcmd (`grep -il`):
    0039 (optimistic concurrency ETag/If-Match), 0049 (bootstrap admin/demo seeding), 0061 (compose
    health/startup order), 0063 (e2e smoke against running stack), 0067 (task detail read model),
    0070 (atomic optimistic concurrency port), 0074 (project access guard generalisation), 0103
    (repository link rules/sync state — the branch-name collation), 0107 (repository clone
    store/sync worker), 0116 (agent run executor delivery/recovery). WS0 writes/amends the ones in
    its own ADR range (0154-0155) plus 0039/0070 per D11; WS2 (ADR 0156) and the lead sweep the rest
    for any remaining contradiction, without rewriting ADRs outside D11's explicit list unless they
    actually contradict the new code.
