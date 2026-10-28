# Database

The development database is SQL Server 2022 in Docker Compose. Copy `.env.example`
to `.env` and replace the sample `MSSQL_SA_PASSWORD` with a private value that
meets SQL Server password complexity rules. The password is required: with it
unset, the SQL Server container refuses to start.

Start SQL Server and run the one-shot initialization service:

```sh
docker compose up -d sqlserver
docker compose up db-init
```

`db-init` waits for SQL Server health, then applies `db/init/*.sql` in lexical
order. `000-create-database.sql` runs against `master`; subsequent scripts run
against `TaskPilot`. `-b` makes sqlcmd stop on SQL errors and the script loop
stops at the first failed file. Re-running `docker compose up db-init` is safe:
the database creation and generated migration script are idempotent.

`010-schema.sql` is generated from the EF migrations; never hand-edit it. From
`src/`:

```sh
dotnet ef migrations script --idempotent --project TaskPilot.Infrastructure.Impl -o ../db/init/010-schema.sql
sed -i '1s/^\xEF\xBB\xBF//; s/\r$//' ../db/init/010-schema.sql   # strip BOM and CRLF the tool writes
```

The `InitialCreate` migration contains one hand-written FK and index
(`TaskItems.AssigneeUserId`, see `docs/db/schema.md`). The development seed contains no
users. See the D2 first Admin bootstrap decision note in `090-dev-seed.sql` for
possible bootstrap approaches.

To reset all local database data and start fresh:

```sh
docker compose down -v
docker compose up -d sqlserver
docker compose up db-init
```

Verified with Docker Desktop (Compose v2.15): from a clean volume `db-init` exits 0,
and a second run on the same volume also exits 0.
