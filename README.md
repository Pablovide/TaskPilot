# TaskPilot

TaskPilot is an AI-first Kanban web platform. It combines an ASP.NET Core API, a
background worker, and a Next.js frontend.

## Structure

```
.github/workflows/ci.yml   CI pipeline
src/                        .NET backend (solution, Domain, Infrastructure, Api, Worker, tests)
web/                         Next.js frontend
docs/adr/                   Architecture decision records
```

## Prerequisites

- .NET 10 SDK (pinned in `src/global.json`)
- Node.js 26.x (pinned in `web/.nvmrc`)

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
