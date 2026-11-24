# Running TaskPilot locally

## Docker Compose

Prerequisites: Docker Desktop with its daemon running, Compose v2, and a host with ports 3000, 8080, 1433, 5672 and 15672 available.

From the repository root, copy the development environment and start the complete stack:

```bash
cp .env.example .env
docker compose up --build
```

The first API start creates the administrator from `Admin__Email` and `Admin__Password`. The sample `.env` values are development-only. Demo data is loaded when `Seed__DemoData=true`.

| Service | URL |
| --- | --- |
| Web app | http://localhost:3000 |
| API | http://localhost:8080 |
| API health | http://localhost:8080/health |
| RabbitMQ management | http://localhost:15672 |
| SQL Server | localhost:1433 |

RabbitMQ management credentials are `RABBITMQ_DEFAULT_USER` and `RABBITMQ_DEFAULT_PASS` from `.env`. Stop with `docker compose down`. To reset the database and broker, including the administrator and demo data, run `docker compose down -v` and start the stack again.

## Attachment files

Uploaded task attachments are stored as files, not in the database (ADR 0087). Under Compose they live on the named volume `attachments` (Docker names it `<project>_attachments`), mounted at `/var/lib/taskpilot/attachments` in the `api` service only; the path is the `Attachments__RootPath` setting. Files are stored as `{projectId}/{taskId}/{attachmentId}` with no file extension, and the original name is kept only in the database. The size limit is `Attachments__MaxSizeBytes` (default 10485760, 10 MiB).

- Keep the files: `docker compose down` leaves the volume alone.
- Wipe everything (database, broker, attachments): `docker compose down -v`.
- Wipe only the attachment files: `docker compose down`, then `docker volume rm <project>_attachments` (list with `docker volume ls`), then start again. Attachment rows in the database then point to missing files and download answers 404 `Tasks.AttachmentContentMissing`.

Without Docker, set `Attachments__RootPath` to any writable folder; when unset, the API uses a `taskpilot-attachments` folder under the system temp directory.

## Without Docker

Install .NET 10, Node.js 24, SQL Server, and RabbitMQ. Apply `db/init/*.sql` to the local SQL Server, then set the connection string and `Messaging__RabbitMq__Host`, `Messaging__RabbitMq__Port`, `Messaging__RabbitMq__User`, and `Messaging__RabbitMq__Password` environment variables for both hosts. Configure `Jwt__Issuer`, `Jwt__Audience`, `Jwt__SigningKey`, `Admin__Email`, `Admin__Password`, and `Seed__DemoData` for the API.

Run each process in a separate terminal:

```bash
cd src
dotnet run --project TaskPilot.Api
dotnet run --project TaskPilot.Worker
```

```bash
cd web
npm ci
$env:API_INTERNAL_URL = "http://localhost:8080" # PowerShell; use export on bash. Read at `next build`/`next dev` start: the rewrite destination is frozen into the build, so the web image takes it as build arg `API_INTERNAL_URL` (compose sets http://api:8080)
npm run dev
```

## Troubleshooting

- Check readiness with `docker compose ps`; API and web wait for healthy dependencies, while API and Worker retry broker connections during startup.
- If a host port is occupied, stop the conflicting process before starting Compose.
- If bootstrap credentials need to change, edit `.env`; existing SQL data keeps the already created administrator. Use `docker compose down -v` to initialize a fresh database.
- For schema startup failures, inspect `docker compose logs db-init sqlserver`.
- OpenAPI/Swagger is available at http://localhost:8080/swagger in Development.

## End-to-end tests (Playwright)

The Playwright suite (`web/e2e`) runs against a running stack and does not start one. From the repository root:

```bash
# Raise the login and session-refresh rate limits for this stack only (defaults 10 and 60 per minute per IP; .env.example keeps them).
RateLimiting__Login__PermitLimit=200 RateLimiting__Refresh__PermitLimit=600 docker compose up --build -d --wait
# PowerShell: $env:RateLimiting__Login__PermitLimit = "200"; $env:RateLimiting__Refresh__PermitLimit = "600"
cd web
npm ci && npx playwright install chromium
E2E_MEMBER_PASSWORD="<Seed__DemoPassword from .env>" npx playwright test
```

- `E2E_MEMBER_PASSWORD` (or `Seed__DemoPassword` in the environment) is the password of the seeded members; `E2E_ADMIN_EMAIL` and `E2E_ADMIN_PASSWORD` override the administrator defaults of `.env.example`.
- A Playwright global setup (`web/e2e/global-setup.ts`) logs in once per seeded user and shares the access tokens with the API specs through `web/e2e/.auth/` (git-ignored). The suite also works without the override: logins wait on `429` (`Retry-After`) and retry, it is only slower (about 2 minutes extra with the default limit).
- Screenshots of the admin screens are written to `docs/orchestration/users-rbac/screens/` (`SCREENSHOT_DIR` overrides).
- The specs create their own users, teams and projects with unique names and never change the seeded accounts. There is no delete operation, so test data accumulates until `docker compose down -v`.
