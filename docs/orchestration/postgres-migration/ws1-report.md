# WS1 report: runtime and CI (PostgreSQL migration)

## Summary

The Compose stack, `.env.example`, the hand-written `db/init` scripts and the CI workflow use PostgreSQL 17 instead of
SQL Server. `postgres` + `db-init` were run live on this Apple Silicon host (native aarch64) with a placeholder schema;
all Compose override combinations parse. `api`, `worker`, `web` and the e2e suites were not run: they need WS0's code and
its generated `010-schema.sql`.

Until WS0's Postgres `db/init/010-schema.sql` is merged, `db-init` fails on this branch, because that file is still T-SQL.

## Files

| File | Change |
| --- | --- |
| `docker-compose.yml` | `sqlserver` -> `postgres`; `db-init` on `postgres:17-alpine` with `psql`; `api`/`worker` connection strings and `depends_on`; volume `taskpilot-sql-data` -> `taskpilot-pg-data`; `MSSQL_SA_PASSWORD` -> `POSTGRES_PASSWORD` |
| `docker-compose.e2e-git.yml` | `sqlserver` -> `postgres` in `Git__AllowedHosts` (api and worker) and in the comment |
| `.env.example` | `MSSQL_SA_PASSWORD` -> `POSTGRES_PASSWORD`, same development value |
| `.github/workflows/ci.yml` | `e2e-ai` job: `sqlserver` -> `postgres` in the explicit service list (the only SQL Server reference in the file) |
| `db/init/000-create-database.sql` | Deleted; `POSTGRES_DB` creates the database |
| `db/init/090-dev-seed.sql` | `PRINT`/`GO` -> `\echo`; message and DECISION prose unchanged |
| `docs/orchestration/postgres-migration/ws1-report.md` | This report |

Scanned, no SQL Server reference, not changed: `docker-compose.e2e.yml`, `docker-compose.host-gateway.yml`,
`docker-compose.gpu.yml`.

The new service:

```yaml
postgres:
  image: postgres:17-alpine
  environment:
    POSTGRES_DB: taskpilot
    POSTGRES_USER: taskpilot
    POSTGRES_PASSWORD: ${POSTGRES_PASSWORD}
    POSTGRES_INITDB_ARGS: "--locale-provider=icu --icu-locale=und"
  ports:
    - "127.0.0.1:5432:5432"
  volumes:
    - taskpilot-pg-data:/var/lib/postgresql/data
  healthcheck:
    test: ["CMD-SHELL", "pg_isready -h 127.0.0.1 -U taskpilot -d taskpilot"]
    interval: 10s
    timeout: 5s
    retries: 10
    start_period: 10s
```

## Decisions implemented (D-ids)

- **D8**, except the generated `010-schema.sql` (WS0): `db-init` uses the same image and runs
  `psql -v ON_ERROR_STOP=1` over `db/init/*.sql` in order, always against `taskpilot`.
- **D9**: service, environment, volume, loopback port, connection strings, `depends_on`, arm64 check.
- **D10**, workflow part: references replaced. "e2e jobs green" is NOT verified (see Verification). CI has no live-SQL
  step, so `TASKPILOT_PG_TEST` needs nothing in the workflow.

## Tests added (each named)

None. This brief owns no test files.

## ADRs written or superseded

None; the brief assigns none to WS1. The two collation and health check decisions below should be mentioned in the
D11 ADR (0154) by its owner.

## Verification (each command, its result)

`docker compose --env-file .env.example <files> config -q`:

| Files | Result |
| --- | --- |
| `docker-compose.yml` | exit 0 |
| + `docker-compose.e2e.yml` | exit 0 |
| + `docker-compose.host-gateway.yml --profile ai` | exit 0 |
| + `docker-compose.e2e-git.yml` | exit 0 |
| + `docker-compose.gpu.yml --profile ai` | exit 0 |

Before the last two edits (`POSTGRES_INITDB_ARGS`, the `db-init` tmpfs), `--profile ai` alone and e2e + e2e-git together
also gave exit 0; those two were not repeated.

Live smoke test, project `taskpilot`, real `docker-compose.yml` plus a scratch override that mounted a placeholder
`010-schema.sql` and a copy of the real `090-dev-seed.sql` (nothing of it is committed):

| Check | Result |
| --- | --- |
| Clean volume: `postgres` healthy, `db-init` applies both scripts | exit 0 |
| `db-init` again on the same volume | exit 0 (run before the last two edits) |
| A script with an SQL error | `db-init` stops, exit 3 (run before the last two edits) |
| Server platform | PostgreSQL 17.12, aarch64 |
| Port 5432 reachable from the host on 127.0.0.1 | yes |
| Sort order with the final settings | `Ángel,apple,banana,Bob,Zed`; `'abc' = 'ABC'` is false; `COLLATE "C"` still sorts by code point |
| Clean-up | `down -v`; no container, volume or network of the project left |

arm64. "Manifest" is `docker manifest inspect <image>` listing linux/arm64; "run" is `uname -m` in a container returning
`aarch64`:

| Image | Used by | arm64 in manifest | Run natively |
| --- | --- | --- | --- |
| `postgres:17-alpine` | default stack | yes | yes |
| `rabbitmq:4-management` | default stack | yes | yes |
| `ollama/ollama:0.40.18` | `--profile ai` | yes | not run by WS1 (large image) |
| `node:22-alpine` | e2e override | yes | yes |
| `node:22-bookworm-slim` | e2e override | yes | yes |
| `node:24-alpine` | `web/Dockerfile` base | yes | not run by WS1 |
| `mcr.microsoft.com/dotnet/sdk:10.0` | api/worker build | yes | not run by WS1 |
| `mcr.microsoft.com/dotnet/aspnet:10.0` | api/worker runtime | yes | not run by WS1 |

NOT RUN:

- Full stack, Playwright e2e and the CI workflow: they need WS0's code, and nothing is pushed.
- Backend and web build, format, lint and test commands: WS1 changes no file under `src/` or `web/`.

## DECISION items

1. **ICU default collation** (`POSTGRES_INITDB_ARGS`, an addition to the brief's definition). With the image's default
   locale, `ORDER BY` sorts by code point (measured: `Zed, apple, banana`). Team, project and user lists are ordered by
   name in SQL, so their API order would change. The ICU root locale keeps a language-aware order. Comparison remains
   case-sensitive, so D5 is still needed. `initdb` reads the setting only on an empty volume.
2. **Health check over TCP** (`-h 127.0.0.1`, an addition to the brief's definition). On a new volume the image first runs
   a temporary server on the Unix socket only; a socket check could report healthy too early and make `db-init` fail.
   This follows from how the image starts; the failure itself was not reproduced.
3. **`tmpfs` on `db-init` at `/var/lib/postgresql/data`**. The image declares that path as a `VOLUME`, so each `db-init`
   container created an empty anonymous volume (observed; gone with the tmpfs).
4. **`worker` depends on `postgres` healthy explicitly**. It only had that through `db-init` before; D9 asks for both.
5. **Commit messages** follow the repository's Conventional Commits style by hand: the `caveman-commit` skill is not
   installed in this session.

## Requests for changes outside owned files

**Lead or whoever owns `web/e2e` (needed for the e2e suites; no current brief seen by WS1 covers it)**

- `web/e2e/support.ts:590`: `SQL_CONTAINER` defaults to `taskpilot-sqlserver-1`; it must be `taskpilot-postgres-1`.
  Otherwise the F6 regression test in `api-analyst.spec.ts` **skips silently**, and CI stays green without running it.
- `web/e2e/support.ts:598-600`: `forceTaskToToDoInDatabase` runs `sqlcmd`. Replace with `psql` in the container, with
  quoted names, for example
  `psql -v ON_ERROR_STOP=1 -U taskpilot -d taskpilot -c 'UPDATE tasks."TaskItems" SET "Status" = 1 WHERE "Id" = ...'`.
  The image's local socket needs no password. The double quotes must survive the `sh -c` quoting.
- `web/e2e/api-repository.spec.ts:307-308`: host `sqlserver` -> `postgres`, to match `docker-compose.e2e-git.yml`.
  These tests run only with `E2E_GIT_FILTER=1`.

**WS0**

- Generate `db/init/010-schema.sql` without BOM and with LF line endings, as `db/README.md` describes.
- `psql` needs no batch separator and the script runs as user `taskpilot` in database `taskpilot` (lower case).
- If a live test database is created by hand elsewhere, use the same ICU locale to get the same sort order.

**WS2 (docs)**

- `db/README.md`: service `postgres`, `POSTGRES_PASSWORD`, no `000-create-database.sql`, one database, `ON_ERROR_STOP`
  instead of `-b`, no password complexity rule (the variable must still be non-empty on a new volume).
- `docs/architecture/overview.md:52,58,69`: service name, port 5432, volume `taskpilot-pg-data`.
- `docs/dev/running-locally.md:5,102,172`: port 1433 -> 5432, service name in the table and in the `logs` command.
- Upgrade note: an existing `.env` must gain `POSTGRES_PASSWORD`. `POSTGRES_PASSWORD` is applied only when the volume is
  created, so changing it later needs `docker compose down -v`. The old `taskpilot_taskpilot-sql-data` volume is no
  longer declared, so the new `down -v` does not remove it; use `docker volume rm taskpilot_taskpilot-sql-data`.
