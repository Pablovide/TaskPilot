# TaskPilot

TaskPilot is an AI-first Kanban web platform. It combines an ASP.NET Core API, a
background worker, and a Next.js frontend.

## Structure

```
.github/workflows/ci.yml   CI pipeline (build/test backend, lint/build web, build images)
docker-compose.yml          Runs api, worker and web containers
src/                        .NET backend (solution, Domain, Infrastructure, Api, Worker, tests)
web/                         Next.js frontend
docs/adr/                   Architecture decision records
```

## Prerequisites

- .NET 10 SDK (pinned in `src/global.json`)
- Node.js 26.x (pinned in `web/.nvmrc`)
- Docker (optional, for container builds)

## Backend

```bash
cd src
dotnet restore TaskPilot.slnx
dotnet build TaskPilot.slnx --no-restore -c Release
dotnet format TaskPilot.slnx --verify-no-changes --no-restore
dotnet test TaskPilot.slnx --no-build -c Release
```

## Frontend

```bash
cd web
npm ci
npm run lint
npm run typecheck
npm run build
```

## Docker

Each application has its own Dockerfile. The .NET images use `src/` as the
build context; the web image uses `web/`.

```bash
docker compose up --build
```

| Service  | URL                   |
| -------- | --------------------- |
| `api`    | http://localhost:5297 |
| `web`    | http://localhost:3000 |
| `worker` | no exposed port       |

Build a single image:

```bash
docker build -f src/TaskPilot.Api/Dockerfile -t taskpilot-api src
docker build -f src/TaskPilot.Worker/Dockerfile -t taskpilot-worker src
docker build -t taskpilot-web web
```

## CI

`.github/workflows/ci.yml` runs on pushes to `main` and on pull requests:

- **backend**: locked restore, build and test of `src/TaskPilot.slnx`
- **web**: `npm ci`, lint, typecheck and build
- **docker**: builds the api, worker and web images (no push) after the above pass
