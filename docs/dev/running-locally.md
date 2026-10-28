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
