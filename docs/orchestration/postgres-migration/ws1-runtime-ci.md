# WS1 — Runtime and CI (PostgreSQL migration)

Read first, in order: `docs/orchestration/postgres-migration/shared-rules.md` (section 0 + shared
rules — this governs everything below), `docs/orchestration/postgres-migration/contract.md` (D1-D11,
the fixed decisions and the lead's concrete inventory), then this file.

Also read before writing anything: `docker-compose.yml`, `docker-compose.e2e.yml`,
`docker-compose.e2e-git.yml`, `docker-compose.host-gateway.yml`, `docker-compose.gpu.yml`,
`.env.example`, `.github/workflows/ci.yml`, `db/README.md`.

## Mission

Make the whole Docker Compose stack and CI workflow run on PostgreSQL instead of SQL Server (D8-D10
of the contract), on linux/arm64 natively (no qemu emulation) on Pablo's Apple Silicon Mac. You work
in parallel with WS0 against the same `feat/postgres` base; you do NOT depend on WS0's finished
migration to do your own file edits (you're changing compose/CI/env files, not C# code), but the
integrated stack obviously needs WS0's code to actually start — that integration happens after both
of you report, in the lead's phase 2.

## Owns (you may edit these; everyone else must route changes through you)

- `docker-compose.yml` (replace the `sqlserver` service with `postgres`; update `db-init`, `api`,
  `worker` connection strings and `depends_on`)
- `docker-compose.e2e.yml`, `docker-compose.e2e-git.yml`, `docker-compose.host-gateway.yml`,
  `docker-compose.gpu.yml` (any SQL-Server-specific reference — mainly `docker-compose.e2e-git.yml`'s
  `sqlserver` hostname in its Git-allow-list test, which becomes `postgres`)
- `.env.example` (replace `MSSQL_SA_PASSWORD` with `POSTGRES_PASSWORD`)
- `db/init/000-create-database.sql` (remove it — D8 says Postgres creates the DB from
  `POSTGRES_DB`; confirm the `db-init` service no longer references it)
- `db/init/090-dev-seed.sql` (port the T-SQL `PRINT`/`GO` to Postgres syntax — DO NOT change its
  meaning, it stays "no reference data to seed"; a `\echo` in psql or just a comment, your call)
- `.github/workflows/ci.yml` (every SQL Server reference, both `docker compose ... up` lines that
  name `sqlserver`)
- Your own additions to `docs/orchestration/postgres-migration/ws1-report.md`

Do NOT touch: anything under `src/` (WS0), `db/init/010-schema.sql` (WS0 generates it from their
migration — you may need to regenerate/re-copy it AFTER WS0 merges if the lead asks you to in a
follow-up, but not during your own phase-2 pass), `docs/dev/running-locally.md`, `docs/db/schema.md`,
`db/README.md`'s prose (WS2 — though you should tell WS2 in your report exactly what changed so
their docs pass is accurate), `RepositoryLinkConcurrencySqlTests.cs` (WS2).

## What to do

1. **`docker-compose.yml`.** Replace the `sqlserver` service (and `db-init`'s image) with:
   ```yaml
   postgres:
     image: postgres:17-alpine
     environment:
       POSTGRES_DB: taskpilot
       POSTGRES_USER: taskpilot
       POSTGRES_PASSWORD: ${POSTGRES_PASSWORD}
     ports:
       - "127.0.0.1:5432:5432"
     volumes:
       - taskpilot-pg-data:/var/lib/postgresql/data
     healthcheck:
       test: ["CMD-SHELL", "pg_isready -U taskpilot -d taskpilot"]
       interval: 10s
       timeout: 5s
       retries: 10
       start_period: 10s
   ```
   (Check `postgres:17-alpine`'s actual manifest for an arm64 variant before committing to this tag
   — `docker manifest inspect postgres:17-alpine` should show a multi-platform index including
   `linux/arm64`; record the result in your report. If alpine lacks arm64 for some reason, fall back
   to `postgres:17` (debian-based) and say why.) Rename the volume from `taskpilot-sql-data` to
   `taskpilot-pg-data` (or similar) in the `volumes:` top-level block. Update `db-init`'s image to
   the same `postgres:17-alpine` (it needs `psql`, which the postgres image ships), its `depends_on:
   postgres: condition: service_healthy`, and its command loop to use
   `psql -v ON_ERROR_STOP=1 -h postgres -U taskpilot -d taskpilot -f "$$script"` for every script
   except none need the `master`-vs-`TaskPilot` database split SQL Server needed (Postgres's
   `POSTGRES_DB` already creates `taskpilot`, so `000-create-database.sql`'s job disappears —
   confirm with WS0/contract D8 that no script needs a separate "run against the server, not the
   db" step; if one does, keep the branching, adapted). Pass `PGPASSWORD=${POSTGRES_PASSWORD}` as an
   environment variable to `db-init` so `psql` doesn't prompt. Update `api` and `worker`'s
   `ConnectionStrings__TaskPilot` to
   `Host=postgres;Port=5432;Database=taskpilot;Username=taskpilot;Password=${POSTGRES_PASSWORD}`,
   and their `depends_on` from `sqlserver: condition: service_healthy` to
   `postgres: condition: service_healthy` (keep `db-init: condition: service_completed_successfully`
   as-is).

2. **Other compose files.** `docker-compose.e2e-git.yml` currently appends `sqlserver` to
   `Git__AllowedHosts` for both `api` and `worker` (it resolves on the compose network and the test
   proves the address filter still refuses it, per ADR 0112/task 3.5b C13) — change `sqlserver` to
   `postgres` in both. `docker-compose.e2e.yml`, `docker-compose.host-gateway.yml`,
   `docker-compose.gpu.yml`: scan each for any SQL-Server-specific string; none are expected
   (`e2e.yml` only touches `api`/`worker` env and the fake-claude/llm-stub fixtures,
   `host-gateway.yml` only touches `api`'s `extra_hosts`, `gpu.yml` only touches `ollama`), but
   confirm and report what you found either way.

3. **`.env.example`.** Replace the `MSSQL_SA_PASSWORD=ChangeMe_Str0ng!Passw0rd` line with
   `POSTGRES_PASSWORD=ChangeMe_Str0ng!Passw0rd` (keep the same "Development only" comment above it).
   Grep the whole repo for `MSSQL_SA_PASSWORD` afterwards (besides docker-compose.yml which you
   already changed) to make sure nothing else references the old name — e.g. check
   `.github/workflows/ci.yml` and any other `.env*` file.

4. **`db/init/000-create-database.sql`.** Delete it (D8: `POSTGRES_DB` creates the database).
   Update `db-init`'s script loop in `docker-compose.yml` so it no longer special-cases a
   `000-create-database.sql` file (since it won't exist).

5. **`db/init/090-dev-seed.sql`.** Replace the T-SQL comment-header + `PRINT N'No development
   reference data to seed.'` + `GO` with Postgres-appropriate syntax that preserves the same
   message and the same DECISION comment explaining why there's no seed data here (D2 first-admin
   bootstrap note — keep that prose, just translate the SQL dialect: a plain SQL comment block is
   fine, `psql`'s `\echo` for the message if you want something that actually runs, or just leave it
   as a comment-only file — your call, not a functional requirement since there's genuinely nothing
   to seed).

6. **CI workflow.** `.github/workflows/ci.yml` line ~84: `docker compose -f docker-compose.yml -f
   docker-compose.e2e.yml up --build -d --wait` (no explicit service list — this one is fine as-is
   once the service names inside `docker-compose.yml` change, since it waits on everything). Line
   ~135: `docker compose -f docker-compose.yml -f docker-compose.host-gateway.yml --profile ai up
   --build -d --wait sqlserver rabbitmq api worker web ollama` — change `sqlserver` to `postgres` in
   that explicit service list. Grep the whole file one more time for `sqlserver`, `mssql`, `MSSQL`,
   `sqlcmd` to be sure nothing else needs changing (e.g. check if any job sets `MSSQL_SA_PASSWORD`
   as a CI env/secret substitute — if so, rename to `POSTGRES_PASSWORD` there too).

7. **arm64 verification.** For every image in the full set (default stack: `postgres:17-alpine`,
   `rabbitmq:4-management`; `--profile ai`: `ollama/ollama:0.40.18`; e2e overrides:
   `node:22-alpine`, `node:22-bookworm-slim`), run `docker manifest inspect <image>` (use
   `~/.docker/bin/docker` if `docker` isn't on PATH yet) and confirm a `linux/arm64` platform entry
   exists in the manifest list. The lead already confirmed `rabbitmq:4-management`,
   `ollama/ollama:0.40.18`, `node:22-alpine`, `node:22-bookworm-slim` run natively on this Docker
   Desktop (linux/arm64 backend) as part of other services already running during baseline — you
   still re-verify `postgres:17-alpine` specifically, and spot-check the others since compose pulling
   them is cheap. Record the result (image, confirmed-arm64 yes/no, how checked) for every image in
   your report — this is one of the explicit checks the lead verifies in phase 4.

8. **Smoke test (optional but recommended if time allows).** You can bring up just
   `postgres` + `db-init` (without `api`/`worker`, since those need WS0's code, which you don't have
   yet) to confirm your compose edits to those two services are syntactically and operationally
   correct, once `db/init/010-schema.sql` exists in SOME form — if WS0 hasn't finished yet when you
   get here, you can smoke-test with the OLD SQL Server-generated `010-schema.sql` temporarily
   swapped for a trivial placeholder just to prove `db-init`'s psql loop mechanics work, then put
   back the real file reference (don't commit a placeholder schema file). If this is awkward, skip
   it and rely on `docker compose config` validating syntax plus the lead's phase-2 integration
   smoke test — say in your report which path you took.

## Report

Follow `shared-rules.md`'s report format exactly. Specifically list: the exact new `postgres`
service definition, the volume rename, every file where `sqlserver`/`MSSQL_SA_PASSWORD`/`mssql`
was replaced and with what, the arm64 manifest check results for every image, and whether you
managed any live smoke test of `postgres`+`db-init` alone.

## Verification

`docker compose config` (and with each override combination used in CI/docs:
`-f docker-compose.yml -f docker-compose.e2e.yml`, `-f docker-compose.yml -f
docker-compose.host-gateway.yml --profile ai`, `-f docker-compose.yml -f
docker-compose.e2e-git.yml`) must all parse without error. You don't own any `src/` or `web/` files,
so the backend/web build commands in shared-rules.md don't apply to you — say so in your report
rather than running them pointlessly.
