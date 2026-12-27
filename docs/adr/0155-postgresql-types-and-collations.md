# ADR 0155 - PostgreSQL types, UTC and collations

- Status: Accepted
- Date: 2026-12-13
- Amends: [0103](0103-repository-link-rules-and-sync-state.md) (the collation of the branch name)

## Context

The model was written for SQL Server: its column types, a `datetimeoffset` that keeps the offset, and a default collation that ignores
case. PostgreSQL compares text case-sensitively, and Npgsql only writes `DateTimeOffset` values with offset 0.

## Decision

- **Types.** Npgsql's defaults: `uuid`, `smallint` for the numeric enums and `Score`, `boolean`, `character varying(n)`, `text`,
  `numeric(p,s)`. Schemas, tables and columns keep their PascalCase names, quoted.
- **Time.** `timestamp(3) with time zone`. The precision keeps the rounding to milliseconds of `datetimeoffset(3)`. A model-wide
  converter writes UTC; the instant is unchanged and the offset is not stored. The only values that had another offset are the commit
  dates of repository branches, which now read back in UTC.
- **Team names** are unique whatever the case, as before. `Teams.Name` has the nondeterministic ICU collation `case_insensitive`
  (`und-u-ks-level2`: ignores case, not accents), created by the migration. It covers the unique index, the lookup and the order.
- **Project names and user display names** have the built-in deterministic collation `und-x-icu`. They are not looked up by value, but
  lists are ordered by them, and the official Alpine image sorts by byte: all upper case before all lower case.
- **Branch names** use `"C"`: byte order and case-sensitive, like the binary collation of ADR 0103.
- **Emails and project keys** need nothing: the domain stores them in one case.
- **Migrations.** The ten SQL Server migrations are replaced by one, `InitialPostgres`. There is no data migration: every environment
  is for development, and `docker compose down -v` is the upgrade path. The foreign key and index of `TaskItems.AssigneeUserId` are
  still written by hand in it, because EF Core cannot model them.

The replaced migrations, for the record: `InitialCreate`, `AgentRunStateMachine`, `ActivityTypeAppend`, `ActivityModelAndCost`,
`RepositorySync`, `RepositorySyncConcurrency`, `AnalystRuntime`, `AgentPipeline`, `PostFixes`, `ClaudeCodeProvider`.

## Options considered

- Lower-casing in `TeamName`, as `Email` does: rejected, people would see "demo team" instead of "Demo Team".
- A unique index on `lower("Name")`: rejected, EF Core cannot model it, so it would be one more hand-written statement that a
  regenerated migration loses, and every query on the name would have to repeat `lower()`.
- `citext`: rejected, it needs an extension and compares with the locale of the database.

## Consequences

- The server must be built with ICU. The official images are, Alpine included.
- Pattern matching (`LIKE`) on `Teams.Name` is not supported by PostgreSQL 17 under a nondeterministic collation; nothing uses it.
- PostgreSQL `text` cannot hold the character U+0000, which `nvarchar` could.
