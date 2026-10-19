# WS5 report

## Summary

Added SQL Server 2022 and a one-shot database initializer to the existing Compose file, plus password configuration and database setup guidance. The init loop applies scripts in lexical order, selects `master` for database creation and `TaskPilot` thereafter, and uses `sqlcmd -b -I`. SQL Server 2022 was selected because Microsoft documents `/opt/mssql-tools18/bin/sqlcmd` for that image family; both 2022-latest and 2025-latest tags were present in MCR, but sqlcmd availability for 2025 was not verified.

## Files

- `docker-compose.yml` - adds SQL Server, healthcheck, named data volume, and one-shot initializer.
- `.env.example` - documents a complexity-compliant placeholder and the app connection string key.
- `db/init/000-create-database.sql` - idempotently creates the database.
- `db/init/090-dev-seed.sql` - documents D2 and performs a harmless no-op; no users are seeded.
- `db/README.md` - database setup, rerun, reset, schema generation, and decisions.
- `README.md` - adds the Database section.
- `docs/orchestration/persistence/ws5-report.md` - this report.

## Verification

- `python -c "import yaml,sys; yaml.safe_load(open('docker-compose.yml'))"` - NOT RUN yet.
- `sh -n` on extracted `db-init` command - NOT RUN: `sh` is not installed in this Windows environment; the extraction command also used an unsupported PowerShell parameter.
- `git status --short` - PASS; only the seven owned paths are modified/untracked, with no `.env` or `010-schema.sql`.
- MCR tag list request - PASS; `2022-latest` and `2025-latest` were listed.
- Microsoft Learn container deployment documentation reviewed for sqlcmd path - PASS; SQL Server 2022 path `/opt/mssql-tools18/bin/sqlcmd`.
- `docker compose config` and `docker compose up db-init` - NOT RUN; Docker is not installed on the authoring machine.

## DECISION items

- D2 - No first Admin is seeded. Options: (a) `CreateInitialAdmin` one-off bootstrap reading credentials from environment variables; (b) environment-driven API seed on first start; (c) operator SQL insert using a hash from the application hasher.

## Requests for changes outside owned files

None.

