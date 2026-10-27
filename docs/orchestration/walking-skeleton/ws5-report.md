# WS5 report - Compose, Worker, health, CI

## Summary

Implemented the RabbitMQ dispatcher and Worker consumer, expanded Compose and Dockerfiles, documented local startup, and added an end-to-end CI job. Compose configuration is valid with only `.env.example` copied to `.env`; container builds and startup were not run because the Docker daemon is unavailable. The .NET solution and 854 tests pass; the web build was blocked by Next.js's vulnerability stop, and the existing web config/e2e files needed for the final stack are not present in this worktree.

## Files

- Compose environment and services: `docker-compose.yml`, `.env.example`, `src/.dockerignore`, `web/.dockerignore`
- Images and hosts: `src/TaskPilot.Api/Dockerfile`, `src/TaskPilot.Api/Program.cs`, `src/TaskPilot.Api/Health/DatabaseHealthCheck.cs`, `src/TaskPilot.Infrastructure/InfrastructureServiceCollectionExtensions.cs`, `src/TaskPilot.Infrastructure/Messaging/*`, `src/TaskPilot.Infrastructure/Health/*`, `src/TaskPilot.Worker/*`, `web/Dockerfile`
- CI and operator docs: `.github/workflows/ci.yml`, `docs/dev/running-locally.md`, `README.md`
- Decisions: `docs/adr/0059-rabbitmq-infrastructure-adapter.md` through `docs/adr/0062-compose-e2e-ci.md`

## Decisions implemented (D/A ids)

- D8: extended Compose with SQL Server, `db-init`, RabbitMQ, API, Worker, web, and optional Ollama; added environment configuration, health checks, and health-gated dependencies. Port 5297 was replaced by 8080.
- D9: added a lazy shared RabbitMQ connection, durable topology, persistent mandatory publishing with publisher confirmation tracking, and a prefetch-one manual-ack consumer. Known AgentRun rows are logged and acknowledged; malformed and unknown messages are rejected without requeue. No agent logic is invoked.
- D11: added CI Compose startup, health wait, Playwright invocation, failure report upload, and unconditional teardown.
- A5: registered messaging through an Infrastructure extension and added a single API health-check registration line.
- ADRs 0059-0062 capture the adapter/topology, consumer slice, Compose readiness, and e2e CI decisions.

## Tests added

None. The consumer stays within the D9 load/log/ack contract; its behavior is infrastructure/host code, and A7 does not allow adding an Infrastructure or Worker test project in this workstream.

## Verification

- `dotnet build TaskPilot.slnx -c Release` — passed, 0 warnings.
- `dotnet format TaskPilot.slnx --verify-no-changes` — passed.
- `dotnet test TaskPilot.slnx -c Release` — passed, 854 tests.
- `Copy-Item .env.example .env; docker compose config; Remove-Item .env` — passed; temporary `.env` removed.
- `npm ci` — passed. Local Node is v26.0.0 while the repo requires v24.x; npm also reported two audit findings.
- `npm run lint` — passed.
- `npm run typecheck` — passed.
- `npm run build` — failed after compilation and static generation because Next.js 16.4.0 stopped with `SecurityFatalError` for a known vulnerability and recommended `next upgrade --agent=security --internal-nudge-id=229e392d-a3f2-465c-a9d4-b2ff19ed0a87`. The upgrade was not run because `web/package.json` and its lockfile are lead-owned files.
- Python YAML parse of `.github/workflows/ci.yml` — passed. `actionlint` is unavailable.
- Docker image builds and `docker compose up` — NOT RUN; the Docker daemon is not running, per the contract.

## DECISION items

- DECISION: keep `AgentRunDeliveryDecision` unapplied in this skeleton. D9 limits the consumer to loading, logging, and acknowledging; attempt in the message is logged as informational and the row remains authoritative.
- DECISION: the Worker uses a readiness marker for its Compose health check instead of an HTTP `/health` endpoint. Its current Generic Host project does not reference `Microsoft.AspNetCore.App`, and editing that project file is lead-owned.
- DECISION: implement the API database `IHealthCheck` in the API host, which already has ASP.NET Core health-check types available. Infrastructure's framework-neutral database and RabbitMQ probes are present, but cannot implement `IHealthCheck` without a framework reference.
- DECISION: do not run the Next.js security upgrade in this workstream because it changes lead-owned package manifests. Keep the CI build failure visible for the lead to resolve.

## Requests for changes outside owned files

- Add `<FrameworkReference Include="Microsoft.AspNetCore.App" />` to `src/TaskPilot.Infrastructure/TaskPilot.Infrastructure.csproj` and `src/TaskPilot.Worker/TaskPilot.Worker.csproj` if the lead wants the Infrastructure health checks to implement `IHealthCheck` and Worker to expose a real `/health` endpoint.
- WS4 needs to add `output: "standalone"` to `web/next.config.ts` before the standalone `web/Dockerfile` can build.
- WS6 needs to add the Playwright configuration and `web/e2e/` suite referenced by the new CI job; those paths are absent in this worktree.
- Resolve the Next.js security-blocked web build by updating the lead-owned package manifest/lockfile to a secure version, then rerun `npm run build`.
