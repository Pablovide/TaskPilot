# WS5 - Compose, Worker, health, CI (agent: Codex)

Branch `feat/walking-skeleton-ws5` from `feat/walking-skeleton`. First read `docs/orchestration/walking-skeleton/contract.md` fully
(autonomy, D1-D11, A1-A7, shared rules, especially D5, D8, D9, D11). You run fully non-interactive. The Docker DAEMON IS NOT RUNNING:
validate with `docker compose config` only; everything else is NOT RUN (say so honestly).

## You OWN (exclusive)

`docker-compose.yml`, `.env.example`, `src/TaskPilot.Api/Dockerfile`, `src/TaskPilot.Worker/Dockerfile`, `web/Dockerfile`,
`.dockerignore` files, `src/TaskPilot.Worker/**` (host, appsettings, consumer hosted service), `src/TaskPilot.Infrastructure/Messaging/**`
(RabbitMQ adapter + options + registration extension, one line in the Infrastructure DI), `src/TaskPilot.Infrastructure/Health/**`
(`DatabaseHealthCheck`, `RabbitMqHealthCheck`, registration extension) with one line for Api `/health`, `.github/workflows/ci.yml`
(add job `e2e`; keep existing jobs), `docs/dev/running-locally.md`, the README "run" section, ADRs 0059-0062 (suggested: RabbitMQ
adapter and topology declaration incl. DLX; consumer idempotency for the slice; compose healthchecks and startup ordering; e2e CI job),
`docs/orchestration/walking-skeleton/ws5-report.md`.

## Work

1. RabbitMQ adapter (`RabbitMQ.Client` 7.x, async API): `RabbitMqAgentRunDispatcher : IAgentRunDispatcher` publishing `RunAgentRun
   { AgentRunId, Attempt }` persistent, mandatory, publisher confirms, to exchange `taskpilot.agents`; topology declaration
   (idempotent) per `docs/architecture/messaging.md` and ADR 0025: exchange, queue `agent-runs`, DLQ `agent-runs.dlq` via dead-letter
   exchange, prefetch 1, manual ack, durable. Options from `Messaging__RabbitMq__Host/Port/User/Password` (already in compose).
   Connection created lazily and shared; retry with backoff at startup (broker may still be starting).
2. Worker consumer (`AgentRunConsumer : BackgroundService`): receive, deserialize, load the AgentRun by id via the repository
   port, log (id, attempt, status), ack. Unknown id or poison message: log and reject to the DLQ without requeue. NO agent logic.
   Use `AgentRunDeliveryDecision` only if it is trivial to apply; otherwise keep to the contract (D9) and note it.
   Pure parts (message (de)serialisation, decision wiring) tested in Domain.Tests only if they live in Domain (A7); otherwise
   keep them small.
3. Health: custom `IHealthCheck` classes; Api `/health` = DB check; Worker exposes `/health` too (the Worker host can map a minimal
   endpoint with `Microsoft.AspNetCore.App` framework reference ONLY if that needs no new package and no csproj edit; csproj edits
   are lead-only: if needed, request `<FrameworkReference Include="Microsoft.AspNetCore.App" />` or switch to the
   `Microsoft.NET.Sdk.Web` SDK from the lead, and meanwhile implement the health check class and a TCP/file-based fallback
   healthcheck for compose). DECISION recorded either way.
4. Dockerfiles: keep the existing structure (restore with `--locked-mode`, copy lock files, non-root runtime). Add: Worker csproj
   chain + Infrastructure; `HEALTHCHECK` is done in compose (images have no curl: use `dotnet`-free options such as
   `bash -c '</dev/tcp/localhost/8080'` on aspnet images, or add a tiny healthcheck approach and document it). `web/Dockerfile`:
   multi-stage, `output: "standalone"` (WS4 adds it to `next.config.ts`; until merged, note it), `node:24-alpine`, non-root,
   `HOSTNAME=0.0.0.0`, copy `.next/standalone`, `.next/static`, `public`.
5. `docker-compose.yml` (extend): `api` (port 8080 published as `8080:8080`; env `ConnectionStrings__TaskPilot` built from
   `MSSQL_SA_PASSWORD`, `Jwt__Issuer/Audience/SigningKey`, `Admin__Email/Password`, `Seed__DemoData`, `ASPNETCORE_ENVIRONMENT`,
   Messaging__RabbitMq__*), `worker`, `web` (`API_INTERNAL_URL=http://api:8080`), `sqlserver`, `rabbitmq`, `db-init` (keep), `ollama`
   under `profiles: ["ai"]`. `depends_on` with `condition: service_healthy` (api waits for sqlserver healthy AND `db-init`
   `service_completed_successfully`; web waits for api healthy; worker for rabbitmq + db). Healthcheck on every long-running service.
   Remove the old `5297:8080` mapping. Named volumes kept. Compose project must start with only `cp .env.example .env`.
6. `.env.example`: every variable, dev-only placeholders: MSSQL, RabbitMQ, `Jwt__Issuer`, `Jwt__Audience`, `Jwt__SigningKey`
   (obviously fake, >= 32 chars), `Admin__Email` (`admin@taskpilot.local`), `Admin__Password` (dev placeholder meeting the password
   rules), `Seed__DemoData=true`, `RateLimiting__*` if WS1 asks. Documented with comments.
7. `ci.yml` job `e2e`: checkout, `cp .env.example .env`, `docker compose up --build -d --wait` (or poll health), setup-node 24, `npm ci`
   in `web/`, `npx playwright install --with-deps chromium`, `npx playwright test` with `BASE_URL=http://localhost:3000`, upload
   `web/playwright-report` on failure, `if: always()` step `docker compose down -v`. Parse with a YAML parser; actionlint if installed.
8. `docs/dev/running-locally.md`: prerequisites, one-command run, URLs/ports, bootstrap admin from `.env`, reset (`down -v`),
   running without Docker (dotnet + npm), troubleshooting. README run section links it.

## Acceptance

Shared-rule commands pass for what you touched (0 warnings, format clean, tests). `docker compose config` passes with `.env` copied
from `.env.example` (delete the copy afterwards). Docker image builds / `up` are NOT RUN (daemon) and listed as such.
