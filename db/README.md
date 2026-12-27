# Database

The development database is PostgreSQL 17 in Docker Compose (service `postgres`, image
`postgres:17-alpine`, native on arm64 and amd64). Copy `.env.example` to `.env` and replace
the sample `POSTGRES_PASSWORD` with a private value. The password is required: with it
empty, the container refuses to initialize a new volume. It is applied only when the volume
is created, so changing it later needs a reset (below).

Start PostgreSQL and run the one-shot initialization service:

```sh
docker compose up -d postgres
docker compose up db-init
```

The image creates the `taskpilot` database and user (`POSTGRES_DB`, `POSTGRES_USER`) the first
time it starts. `db-init` waits for PostgreSQL health, then applies `db/init/*.sql` to that
database in lexical order with `psql -v ON_ERROR_STOP=1`, so it stops at the first SQL error.
Re-running `docker compose up db-init` is safe: the generated migration script is idempotent.

`010-schema.sql` is generated from the EF migrations; never hand-edit it. From
`src/`:

```sh
dotnet ef migrations script --idempotent --project TaskPilot.Infrastructure.Impl -o ../db/init/010-schema.sql
perl -pi -e 's/^\xEF\xBB\xBF//; s/\r$//' ../db/init/010-schema.sql   # strip BOM and CRLF the tool writes
```

The `InitialPostgres` migration contains one hand-written FK and index
(`TaskItems.AssigneeUserId`, see `docs/db/schema.md`). EF Core does not generate them, so keep
them if you ever regenerate the migration. The development seed contains no
users. See the D2 first Admin bootstrap decision note in `090-dev-seed.sql` for
possible bootstrap approaches.

To open a SQL prompt (table and column names are case-sensitive and need double quotes, for
example `SELECT "Key" FROM projects."Projects";`):

```sh
docker compose exec postgres psql -U taskpilot -d taskpilot
```

To reset all local data and start fresh (this also removes the broker, attachment and repository
volumes):

```sh
docker compose down -v
docker compose up -d postgres
docker compose up db-init
```
