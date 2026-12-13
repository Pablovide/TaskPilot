# ADR 0156 - PostgreSQL tests and live SQL verification

- Status: Accepted
- Date: 2026-12-13
- Amends: [0112](0112-git-repository-e2e-strategy.md) (the internal name of the address filter case)
- Relates to: [0103](0103-repository-link-rules-and-sync-state.md), [0122](0122-deterministic-ollama-stub-for-analyst-e2e.md),
  [0154](0154-postgresql-xmin-concurrency.md), [0155](0155-postgresql-types-and-collations.md),
  [0157](0157-postgresql-instead-of-sql-server.md)

## Context

Some rules only a real server can prove: races on `xmin`, collations, unique violations. Those tests were opt-in behind
`TASKPILOT_SQL_TEST`, and the one for repository links migrated down to `RepositorySync` and up again, a migration that no longer
exists. Two E2E files also named the SQL Server container, and one of them ran `sqlcmd` in it. With the old container name the F6
analyst regression would have been skipped, not failed.

## Decision

- **One switch.** Every live database test uses `PostgresFactAttribute` and `TASKPILOT_PG_TEST`, a connection string of a role that
  may create databases. `LiveSqlFactAttribute` and `TASKPILOT_SQL_TEST` are removed. The trait stays `LiveSql`. Each test migrates a
  database with a random name and drops it. The tests stay opt-in and no CI job sets the variable.
- **`RepositoryLinkConcurrencySqlTests` keeps only what is specific to the link**, whose version is separate from its project's: two
  writers queuing the same sync, an unlink against a concurrent sync write, and a sync write and a project write that do not
  conflict. Races on aggregate roots are in `PostgresPersistenceTests`.
- **The migration round trip is dropped.** With a single migration there is no earlier schema to upgrade from.
- **E2E fixture.** `forceTaskToToDoInDatabase` runs `psql` in `taskpilot-postgres-1` (`E2E_SQL_CONTAINER` overrides it) as an argument
  list, without a shell, so the quoted identifiers need no escaping. It checks for `UPDATE 1`, because an `UPDATE` that matches no row
  also exits 0.
- **E2E address filter.** The internal name that must be refused is `postgres`, as in `docker-compose.e2e-git.yml`.

## Options considered

- Deleting the link test as a duplicate: rejected, no other live test covers a token on an entity that is not a root.
- A PostgreSQL service in the backend CI job: not done, it changes the workflow and is outside this batch. Until then these tests
  protect only whoever runs them.
- Testcontainers: rejected, a new package for what a connection string already gives.

## Consequences

- The first migration added after `InitialPostgres` needs its own upgrade test if it changes a table that holds data.
- The F6 test still skips when the Docker CLI cannot reach the container, so a renamed service would hide it again. Check the skipped
  tests of a run, not only its result.
