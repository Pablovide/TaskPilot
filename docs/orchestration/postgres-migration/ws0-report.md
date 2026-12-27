# WS0 report - Persistence core

## Summary

The EF Core layer runs on PostgreSQL through Npgsql (D1-D7). One migration, `InitialPostgres`, replaces the ten SQL Server ones, and
`db/init/010-schema.sql` is generated from it. The solution builds with 0 warnings and every test passes. The migration and the `xmin`
concurrency rules were also run against real PostgreSQL 17.12 servers.

Two things need attention at integration:

- `RepositoryLinkConcurrencySqlTests` compiles but **fails if it is run live**: it migrates down to `RepositorySync`, which no longer
  exists ("The migration 'RepositorySync' was not found"). It stays skipped by default. WS2 has to remove that down/up step.
- PostgreSQL `text` cannot store U+0000. SQL Server could. See "Behaviour changes".

## Files

- `src/Directory.Packages.props`, the four `packages.lock.json` that changed (Api, Api.Tests, Infrastructure.Impl, Worker)
- `src/TaskPilot.Infrastructure.Impl/TaskPilot.Infrastructure.Impl.csproj` (package reference only; approved by the coordinator)
- `src/TaskPilot.Infrastructure.Impl/InfrastructureServiceCollectionExtensions.cs`
- `src/TaskPilot.Infrastructure.Impl/Persistence/`: `TaskPilotDbContext.cs`, `TaskPilotDbContextFactory.cs`, `EfUnitOfWork.cs`,
  `Conventions/**` (new: `UtcDateTimeOffsetConverter.cs`), 12 files of `Configurations/**`, `Migrations/**`
- `src/TaskPilot.Infrastructure.Impl/Queries/TaskReadStore.cs`, `BoardReadStore.cs`
- `src/TaskPilot.Api.Tests/Infrastructure/`: `PostgresModelTests.cs` and `PostgresPersistenceTests.cs` (new), `AgentRunMappingTests.cs`,
  `AiProviderEndpointMappingTests.cs`, `DetachedAggregateUpdateTests.cs`, `InProcessDomainEventDispatcherTests.cs`,
  `RepositoryLinkMappingTests.cs`, `RepositoryLinkConcurrencySqlTests.cs` (WS2's file; approved mechanical port)
- `db/init/010-schema.sql`
- `docs/adr/0154-*.md`, `0155-*.md` (new), `0039-*.md`, `0070-*.md` (amended)

`TaskPilotDbContext.cs` is not named in the "Owns" list. It declares the collation and the history table name that both registration
points share.

## Decisions implemented

- **D1** `UseNpgsql` with history table `__EFMigrationsHistory` in both registration points. Schemas and PascalCase names unchanged; the
  index, key and check names of the old and the new script are identical.
- **D2** `Version` is a shadow `uint` mapped to `xmin` on the eight aggregate roots and `RepositoryLink`. `IOptimisticUnitOfWork` and the
  read models keep `long`. A write to a child row does not change the root's `xmin` by itself: the guarantee is still that every task
  command sets `UpdatedAt`. Confirmed live.
- **D3** Types, the filter, the collation and also every CHECK constraint, which used `[Column]` quoting and was not in the inventory.
  The re-grep for `FromSql`, `ExecuteSql`, `SqlQuery`, `HasDefaultValueSql` and `HasComputedColumnSql` finds nothing.
- **D4** Model-wide `UtcDateTimeOffsetConverter`. No code uses `DateTimeOffset.Now` or `DateTime.Now`. No existing test asserted a
  non-UTC offset, so none changed for that reason.
- **D5** See the audit below.
- **D6** `PostgresException` with SQLSTATE 23505, same mapping to `PreconditionFailed`.
- **D7** One migration. The hand-written FK and index on `TaskItems.AssigneeUserId` from `InitialCreate` are carried over; EF does not
  generate them, so a plain regeneration would have lost them without an error.
- **D8 (script only)** `010-schema.sql`: ASCII, LF, no BOM, idempotent.

### D5 audit (for status.md)

| Item | Relied on the case-insensitive collation? | Result |
|---|---|---|
| `Teams.Name`: unique index and `ExistsByNameAsync` | Yes | `case_insensitive` ICU collation on the column |
| `Users.Email` | No, lower-cased by the domain | none |
| `Projects.Key` | No, upper case only by the domain | none |
| `Projects.Name` | Not compared, but lists are ordered by it | `und-x-icu`, order only |
| `Users.DisplayName` | Not compared, but members are ordered by it | `und-x-icu`, order only |
| `RepositoryLinks.Url` | No lookup by value | none |
| `RefreshTokens.TokenHash` | Looked up, but it is a hash the application writes | none; now an exact match |
| `RepositoryBranches.Name` | No, deliberately case-sensitive | `"C"` |

### Behaviour changes

- `version` and `ETag` values are `xmin` numbers (D2). They are still positive integers, but not consecutive.
- Branch `lastCommitAt` is returned in UTC instead of the committer's offset (D4). The instant is the same.
- Text with U+0000 (for example `\u0000` in a JSON comment body) is refused by PostgreSQL and would surface as a 500. This comes from
  PostgreSQL's documented limit; I did not test it and did not change it, because the contract does not settle it.

## Tests added

`src/TaskPilot.Api.Tests/Infrastructure/PostgresModelTests.cs` (always run, no database):

- `EveryAggregateRootAndTheRepositoryLinkUseXminAsTheirVersion`
- `TheMigrationMatchesTheModelAndCreatesNoVersionColumn`
- `TheMigrationKeepsTheHandWrittenAssigneeForeignKeyAndIndex`
- `EveryTimestampIsWrittenInUtcWithMillisecondPrecision`
- `TeamNamesAreUniqueUnderACaseInsensitiveCollation`
- `TheLoadedVersionIsTheXminValueAsAPositiveNumber` (2 cases)
- `TheExpectedVersionIsWhatTheUpdateComparesAndAMismatchIsPreconditionFailed`
- `AnExpectedVersionOutsideXminThrowsInsteadOfWrapping` (2 cases)
- `AUniqueViolationIsPreconditionFailed`
- `AnotherDatabaseErrorIsNotTranslated`

`src/TaskPilot.Api.Tests/Infrastructure/PostgresPersistenceTests.cs` (opt-in, `TASKPILOT_PG_TEST`, trait `LiveSql`):

- `AStaleExpectedVersionIsPreconditionFailedAndWritesNothing`
- `OfManySimultaneousWritersExactlyOneWins` (8 writers)
- `ANewCommentMovesTheVersionOfItsTaskAndTheReadModelsShowIt`
- `ADuplicateTaskNumberIsReportedAsALostRace`
- `ATeamNameThatDiffersOnlyInCaseIsTaken`
- `LoginWithAnEmailInAnotherCaseFindsTheUser`
- `ProjectsAndMembersAreListedAlphabeticallyWhateverTheCase` (asserts the project list; members share the same collation)
- `BranchNamesThatDifferOnlyInCaseAreTwoBranchesAndTheirDatesAreStoredInUtc`
- `EveryReadQueryRunsOnPostgres`

Existing assertions changed, all because the generated SQL is now PostgreSQL's: the schema and query text in `AgentRunMappingTests`, and
the schema text and version column type in `RepositoryLinkMappingTests`. The other files only change the provider and comments.

## ADRs written or superseded

- Written: 0154 (xmin concurrency), 0155 (types, UTC, collations, single migration and the list of the old ones).
- Amended: 0039, 0070.

## Verification

| Command | Result |
|---|---|
| `dotnet restore TaskPilot.slnx --locked-mode` | OK |
| `dotnet list package --vulnerable --include-transitive` | none |
| `dotnet build TaskPilot.slnx -c Release --no-incremental` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | OK |
| `dotnet test TaskPilot.slnx -c Release` | Domain 2402 passed; Api 897 passed, 28 skipped (19 before plus the 9 live tests) |
| `dotnet ef migrations has-pending-model-changes` | no changes |
| `dotnet ef migrations script --idempotent` | OK |
| `010-schema.sql` twice with `psql -v ON_ERROR_STOP=1` on `postgres:17-alpine` | both runs exit 0; 22 tables plus history |
| Live tests with `TASKPILOT_PG_TEST`, PostgreSQL 17.12 | 9 of 9 passed |
| `RepositoryLinkConcurrencySqlTests` live | FAILED, as explained in the Summary (WS2) |
| Web commands | NOT RUN: no web file changed |
| Whole stack (api, worker, compose) | NOT RUN: lead, phase 2 |

The approved container had no published port, so the .NET tests could not reach it from the host. They ran against a temporary native
PostgreSQL 17.12 (Zonky binaries from Maven Central, SHA-1 checked against the one published there) in a scratch folder, on
127.0.0.1:55439. Container, server and files have been removed. The live .NET tests have therefore not run on the Alpine image itself.

## DECISION items

- `ModelConfigurationBuilderExtensions.cs`: `timestamp(3) with time zone`, not the default microseconds, so values round as before.
- `TeamConfiguration.cs`: ICU collation for team names. Lower-casing in the domain changes the names people see. An index on
  `lower("Name")` cannot be modelled by EF and also needs a change in `TeamRepository`, which is not a WS0 file.
- `UserConfiguration.cs`, `ProjectConfiguration.cs`: `und-x-icu` keeps lists alphabetical; the Alpine image sorts by byte.
- `EfUnitOfWork.cs`: checked narrowing to `uint`; a value outside the range throws.
- `Directory.Packages.props`: the `System.Security.Cryptography.Pkcs` pin is gone. `Microsoft.Bcl.Cryptography` **stays**, with a new
  comment: without it `Microsoft.IdentityModel.Tokens` resolves 10.0.2, which has a known vulnerability, and the restore fails.
- Commits follow Conventional Commits; the `caveman-commit` skill is not installed on this host.

## Requests for changes outside owned files

Done with the coordinator's approval:

- `RepositoryLinkConcurrencySqlTests.cs`: `using Microsoft.Data.SqlClient` became `using Npgsql`, `SqlConnectionStringBuilder` became
  `NpgsqlConnectionStringBuilder`, `InitialCatalog` became `Database`, `UseSqlServer` became `UseNpgsql`. Nothing else.

Still to do:

- **WS2**: in that file, the variable name, the SQL Server texts, and the removal of the `MigrateAsync("RepositorySync")` step.
  `PostgresFactAttribute` in `PostgresPersistenceTests.cs` already reads `TASKPILOT_PG_TEST` and can replace `LiveSqlFactAttribute`.
- **WS2**: `docs/db/schema.md` and `db/README.md` (types, collations, `InitialPostgres`, the hand-written FK). On macOS the `sed -i` of
  the recipe in `db/README.md` does not work as written; `perl -pi -e` does.
- **WS1**: the `postgres` image needs ICU. `postgres:17-alpine` has it.
- **Lead**: add 0154 and 0155 to `docs/adr/README.md`; amend ADR 0103, which still says `rowversion` and binary collation (0154 and 0155
  already say they amend it); copy the D5 table to `status.md`.
- **Lead**: comments that still mention SQL Server in `TeamRepository.cs:37`, `ProjectRepository.cs:37`, `TaskItem.cs:12`,
  `BootstrapHostedService.cs:8`, `ProjectAccessTruthTableTests.cs:18` and `AesGcmSecretProtectorTests.cs:17`.
- **Lead**: decide whether U+0000 in user or model text should be refused or removed before it reaches the database.
