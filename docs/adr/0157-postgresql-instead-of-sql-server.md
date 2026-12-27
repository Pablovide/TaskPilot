# ADR 0157 - PostgreSQL instead of SQL Server

- Status: Accepted
- Date: 2026-12-13
- Supersedes: the database choice wherever it was recorded in non-ADR docs (`docs/db/schema.md`, `docs/architecture/overview.md`,
  `db/README.md`, `docs/dev/running-locally.md`)
- See also: [0154](0154-postgresql-xmin-concurrency.md) (optimistic concurrency on `xmin`), [0155](0155-postgresql-types-and-collations.md)
  (types, UTC, collations, the single `InitialPostgres` migration), [0156](0156-postgresql-tests-and-live-sql-verification.md)
  (tests and CI, once written)

## Context

The development and CI stack ran SQL Server 2022 in Docker. `mcr.microsoft.com/mssql/server:2022-latest` has no `linux/arm64`
image (confirmed: its manifest is a single-platform, amd64-only manifest, not a multi-platform index). On an Apple Silicon host
(Docker Desktop's `linux/arm64` backend) it only runs under qemu emulation, where it reliably segfaults on startup
(`qemu: uncaught target signal 11`, container exits 139). This made the whole stack unusable on an arm64 Mac, which is where this
project is now primarily developed.

## Decision

Replace SQL Server with PostgreSQL 17 (`postgres:17-alpine`, which does publish a native `linux/arm64` image) as the only
supported database, through EF Core's Npgsql provider. This is a full replacement, not a dual-provider abstraction: there is one
connection string shape, one SQL dialect in `Persistence/Configurations/**`, and one migration history. See 0154 for how
optimistic concurrency moves from a `rowversion` column to the `xmin` system column, and 0155 for the type, collation and UTC
changes and the single `InitialPostgres` migration that replaces the ten SQL Server ones.

Every environment (local dev, CI, e2e) runs the same way: `docker compose up`, with the `postgres` service instead of
`sqlserver`/`db-init`'s SQL Server image.

## Options considered

- Keep SQL Server for CI/production and add a second, Postgres-only path for arm64 development (two providers, two sets of
  Fluent API configuration, double the migration surface): rejected, this project has one environment shape (development/demo)
  and no production deployment that would justify maintaining two databases.
- Run SQL Server for Linux containers via Rosetta/qemu with more patience or a tuned emulation profile: rejected, the crash is
  a segfault inside the SQL Server binary itself under emulation, not a resource or timeout problem; it is not expected to
  become reliable.
- Azure SQL Edge (`mcr.microsoft.com/azure-sql-edge`), which does publish an arm64 image: rejected, it is SQL Server-compatible
  but not SQL Server itself, has its own limitations, and losing the "same engine as the SQL Server migrations" argument for
  keeping SQL Server removes the main reason to avoid a real migration to Postgres.

## Consequences

- The whole stack now runs natively on Apple Silicon, with no emulation anywhere in the default compose project (every image
  checked for a `linux/arm64` manifest entry, recorded in `docs/orchestration/postgres-migration/status.md` and the WS1 report).
- No data migration: every environment is development/demo data, so `docker compose down -v` (recreate the volume from the new
  `InitialPostgres` migration) is the documented upgrade path, not an in-place schema migration from the old SQL Server shape.
- `.env`/`.env.example` gain `POSTGRES_PASSWORD` in place of `MSSQL_SA_PASSWORD`; an existing `.env` must be updated by hand and
  the old `taskpilot_taskpilot-sql-data` volume removed manually (it is no longer declared, so a plain `down -v` does not
  reach it).
- Everywhere the SQL Server choice was recorded outside an ADR (architecture docs, the database README, the TFG report Pablo
  maintains separately) needs updating; the non-ADR docs are updated by this same batch (see
  `docs/orchestration/postgres-migration/status.md`'s "Impact on the TFG report" section for what is out of this batch's scope).
