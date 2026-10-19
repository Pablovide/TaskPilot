# Database

The development database is SQL Server 2022 in Docker Compose. Copy `.env.example`
to `.env` and replace the sample `MSSQL_SA_PASSWORD` with a private value that
meets SQL Server password complexity rules. The password is required; Compose
fails if it is unset.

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

`010-schema.sql` is generated with
`dotnet ef migrations script --idempotent`; never hand-edit it. The lead owns
generating this file from the EF migration. The development seed contains no
users. See the D2 first Admin bootstrap decision note in `090-dev-seed.sql` for
possible bootstrap approaches.

To reset all local database data and start fresh:

```sh
docker compose down -v
docker compose up -d sqlserver
docker compose up db-init
```

Docker verification was not performed by the author; Docker is not installed on
the authoring machine.
