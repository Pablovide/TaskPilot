# WS2 report - Tests and docs

## Summary

The live repository link test, the two E2E files and the documentation in WS2's scope now match PostgreSQL. All 12 live database tests
pass against the Compose PostgreSQL (the Alpine image, which WS0 could not reach from the host), and the two E2E specs pass 33 of 33
with nothing skipped, including the F6 regression and the address filter cases.

One thing needs an owner: **the G6 evaluation queries in `docs/domain/activity.md` are T-SQL and cannot run on PostgreSQL.** They are
outside WS2's files. See "Requests for changes outside owned files".

## Files

- `src/TaskPilot.Api.Tests/Infrastructure/RepositoryLinkConcurrencySqlTests.cs`
- `web/e2e/support.ts`, `web/e2e/api-repository.spec.ts`
- `docs/db/schema.md`, `db/README.md`, `docs/dev/running-locally.md`, `docs/architecture/overview.md`
- `docs/architecture/messaging.md` (one diagram label; not in the "Owns" list, see DECISION 4)
- `docs/adr/0156-postgresql-tests-and-live-sql-verification.md` (new), `docs/adr/0112-*.md` (amended), `docs/adr/README.md` (row 0156)
- `docs/orchestration/postgres-migration/ws2-report.md`

`web/e2e/global-setup.ts` was checked: it only logs in through the web origin and needs no change.

## Decisions implemented

- **D2** (live proof for `RepositoryLink`): its `xmin` is separate from its project's, and races on it are refused.
- **D10**: `TASKPILOT_SQL_TEST` became `TASKPILOT_PG_TEST`; the E2E files target the `postgres` service.
- **D11**: documentation sweep and ADR 0156.

`schema.md` was compared by eye with the generated `010-schema.sql`. Besides types and collations, this changed: the table count, which
said 21 and is 22 (`RepositoryBranches` was not counted); `AgentRuns.Limits_Profile`, documented as `int`, is `smallint`; and a note that
remarks about "existing rows" describe the replaced migrations.

`running-locally.md` also gained an upgrade note for SQL Server checkouts, the live test command, the `POSTGRES_PASSWORD` pitfall and the
commands to create the database without Docker.

## Tests added

`RepositoryLinkConcurrencySqlTests.cs` (opt-in, trait `LiveSql`):

- `OfTwoContextsQueuingTheSameLinkOnlyTheFirstSaves` (existing; without the migration round trip, and now asserts the exact error)
- `UnlinkingALinkThatChangedMeanwhileIsRefused` (split out of the test above)
- `TheLinkAndItsProjectHaveSeparateVersionsAndDoNotConflict` (new)

No assertion of any other test changed. The upgrade of an existing link row is no longer tested: there is no earlier migration.

## ADRs written or superseded

- Written: 0156.
- Amended: 0112 (the allow-listed internal name is `postgres`).

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | OK |
| `dotnet test TaskPilot.slnx -c Release` | Domain 2402 passed; Api 897 passed, 30 skipped (opt-in tests; 28 before plus the 2 new live ones) |
| Same with `TASKPILOT_PG_TEST` and `--filter Category=LiveSql` | 12 of 12 passed; no test database left behind |
| `npm run lint`, `npm run typecheck`, `npm run build` | OK |
| `npx playwright test e2e/api-analyst.spec.ts e2e/api-repository.spec.ts` with `E2E_GIT_FILTER=1` | 33 passed, 0 skipped |
| `db/README.md` recipe (`dotnet ef migrations script`, then `perl`) on macOS | Byte-identical to the committed `010-schema.sql` |
| "Without Docker" `createdb` options and `db/init/*.sql` as a plain, non-superuser role | OK, 22 tables (run inside the Compose container, not on a native install) |
| Mermaid parse of the edited files | OK, except one diagram that was already broken (below) |
| Grep of the brief over `docs/dev`, `docs/architecture`, `docs/db`, `db/` | Only the upgrade note in `running-locally.md`, on purpose |
| The other Playwright specs | NOT RUN |
| `docker compose config` | NOT RUN separately: no Compose file changed |

For the E2E run, api and worker were recreated with the `e2e` and `e2e-git` overrides and raised rate limits. Afterwards the default
configuration was restored and is healthy. The stub AI provider row and the fake CLI volume were removed. The archived test projects,
users and teams of the run stay in the database, as the suite always leaves them; `docker compose down -v` clears them.

## DECISION items

1. `LiveSqlFactAttribute` is deleted and `PostgresFactAttribute` reused: the needs are the same.
2. The link test file stays, limited to the link's own version (in code and ADR 0156).
3. `forceTaskToToDoInDatabase` calls `psql` without a shell and requires `UPDATE 1` (in code and ADR 0156).
4. `docs/architecture/messaging.md` was edited because the brief's grep covers all of `docs/architecture`.
5. The ADR file name follows the link already present in ADR 0157, not the example in the brief.
6. The F6 test still skips if Docker cannot reach the container. Making that a failure changes the suite's policy (ADR 0122), so it is
   only recorded as a risk in ADR 0156.
7. Commit messages follow Conventional Commits by hand: the `caveman-commit` skill is not installed on this host.

## Requests for changes outside owned files

Needed:

- `docs/domain/activity.md`, the three G6 queries and the text around them (from line 110): they use `[x]` quoting, `nvarchar`,
  `DATEDIFF_BIG` and `+` to join strings. PostgreSQL needs `"x"`, `varchar` or `text`, `EXTRACT(EPOCH FROM (b - a)) * 1000` and `||`.
  Line 9 also says `nvarchar(max)`.

Wording only:

- `docs/api/flows/`: `participant SQL as SQL Server` in `agent-run.md` (2), `auth.md` (3), `board-move.md` (3), `reassignment.md` (2),
  `refinement.md` (2), `repository-link.md` (2).
- "rowversion": `docs/api/conventions.md:212`, `docs/domain/domain-model.md:609`, `docs/api/modules/tasks.yaml:5` and
  `docs/api/modules/admin.yaml:189`. The last one is copied into `docs/api/dist/openapi.bundled.yaml` and the test fixture
  `openapi.bundled.json`, so regenerate both with it.
- `nvarchar` in comments: `TaskItem.cs:12`, `AesGcmSecretProtectorTests.cs:17`. "SQL Server": `ProjectAccessTruthTableTests.cs:18`.
- ADR 0157 says 0156 is "once written"; it is written now.

Found on the way, older than this batch and not changed:

- `docs/db/schema.md` lacks columns that exist: `AiProviderConfigs.CredentialKind` and `MaxUsdPerCall`, `AgentRuns.ReportedCostUsd`.
  The `ActivityEntries` type check is documented as 0..14 and is 0..20. The brief asked to keep columns and checks as they are.
- The second diagram of `docs/architecture/messaging.md` does not parse: the `;` in its last note ends the statement.

### Additions to "Impact on the TFG report"

- The evaluation chapter or appendix, if it quotes the G6 queries: they are T-SQL.
- The number of tables, if taken from `schema.md`: 22, not 21.
- Sequence diagrams with a "SQL Server" participant (overview, messaging, API flows), and the deployment diagram (`sqlserver :1433`,
  volume `taskpilot-sql-data`).
- The testing section, if it names `TASKPILOT_SQL_TEST` or the E2E use of `sqlcmd`.
- The installation appendix: `POSTGRES_PASSWORD`, port 5432, `psql`.
