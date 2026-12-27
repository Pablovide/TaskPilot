# Cross-review 1 - PostgreSQL migration

Reviewed: `f1bc8bd` (same code as `feat/postgres`). Read-only: no source file changed.

**No blocking finding.** 8 findings: 3 non-blocking, 5 nitpicks. The port keeps the behaviour the SQL Server version had. The most
important finding (A1) is a real concurrency gap, but it is older than this batch.

| Id | Area | Severity | Finding |
|---|---|---|---|
| A1 | a | non-blocking, pre-existing | Child-only writes on `User`, `RefinementRound`, `Team` and `Project` do not move the root's version |
| A2 | a, c | non-blocking, already accepted in ADR 0156 | No CI job runs the live tests |
| A3 | a | nitpick | Two comments still describe the old `WHERE Version IS NULL` |
| C1 | c | nitpick | A live test name promises a check on members that it does not make |
| E1 | e | non-blocking | `status.md` tells Pablo that D5 uses `lower()`; it does not |
| E2 | e | nitpick | SQL Server connection string left in a unit test |
| E3 | e | nitpick | Older ADRs still name SQL Server in the present tense |
| E4 | e | nitpick | `docs/db/schema.md` has no note that its older column gaps are known |

## What was run

| Check | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | OK |
| `dotnet test` without the variable | Domain 2402 passed; Api 897 passed, 30 skipped |
| `dotnet test --filter Category=LiveSql` with `TASKPILOT_PG_TEST`, against the Compose PostgreSQL 17.12 (Alpine, aarch64) | 12 of 12 passed, no test database left behind |
| `dotnet ef migrations script --idempotent`, BOM and CR stripped, compared with `db/init/010-schema.sql` | byte-identical |
| Catalog queries, `db-init` log, `/health`, login on the running stack | see (d) |
| `docker compose down -v` + `up` | **NOT RUN**, see (d) |
| Playwright e2e, web build | NOT RUN (outside the brief) |

Side effect: two successful logins as the bootstrap admin added two refresh token rows to the running stack's database.

## (a) D2 - concurrency

### A1 - Child-only writes do not move the root's version (non-blocking, pre-existing)

D2 says "a write to a child entity of an aggregate still changes the root's version". That holds for `TaskItem`, `AgentRun` and
`RepositoryLink`. It does not hold for these methods, which change only child rows, so EF sends no UPDATE for the root:

| Root | Methods |
|---|---|
| `User` | `src/TaskPilot.Domain.Contracts/Identity/Users/User.cs:175` `IssueRefreshToken`, `:195` `RotateRefreshToken`, `:234` `RevokeAllRefreshTokens` when called alone (logout, token reuse) |
| `RefinementRound` | `src/TaskPilot.Domain.Contracts/Agents/Refinement/RefinementRound.cs:144` `AnswerQuestion` |
| `Team` | `src/TaskPilot.Domain.Contracts/Identity/Teams/Team.cs:44` `AddMember`, `:60` `RemoveMember` |
| `Project` | `src/TaskPilot.Domain.Contracts/Projects/Projects/Project.cs:95` `GrantAccess`, `:113` `RevokeAccess` |

Observed on the running stack: a login took the admin's refresh tokens from 3 to 4 while the `xmin` of the `Users` row stayed 742.

Consequences, derived from the code and not reproduced as races:

- **A session can survive a password change.** A refresh loads the user; `ChangePassword` revokes every token and commits; the refresh
  then inserts its new token and updates the old one by `Id` only. Nothing conflicts, so the new token stays active although the
  change must revoke all of them (U4). A role change has the same window. After a deactivation the surviving token is useless,
  because refresh checks `IsActive`, until the user is reactivated.
- **One refresh token can be rotated twice.** Two simultaneous refreshes with the same token both succeed, and the reuse detection of
  ADR 0032 does not see it.
- **An answer can land on a superseded round.** `RefinementCommands.AnswerAsync` writes the task and the question;
  `AnalystRunQueuer` with a retry writes the round and a new run. They share no written root, so both commit.
- `Team` and `Project`: low impact. Adding the same child twice hits the primary key and removing it twice matches no row; both
  already answer 409. Neither resource has an ETag.

Not a regression: `rowversion` also moved only when the root row was updated, and this batch changes no domain logic. It does not
affect `If-Match`, which only tasks use.

Suggested fix: accept it for this batch, record it, and fix it separately. For `User` and `RefinementRound`, have `EfUnitOfWork`
mark an Unchanged root as Modified when one of its children changed. Check the effect on parallel logins first: they would start to
conflict, and `AuthService` uses the `SaveChangesAsync` that throws. Also narrow the wording of D2 to say which aggregates it covers.

### A2 - No CI job runs the live tests (non-blocking, already accepted)

`.github/workflows/ci.yml:25` runs `dotnet test` without `TASKPILOT_PG_TEST`, so all 12 live tests are skipped there. The proof of
the `xmin` races, the ICU collation and the 23505 mapping exists only when somebody runs them by hand. ADR 0156 lines 21 and 34
record this choice.

Suggested fix: none needed in this batch. As a follow-up, add a `postgres:17-alpine` service and the variable to the backend job.

### A3 - Stale comments about detached aggregates (nitpick)

`src/TaskPilot.Infrastructure.Impl/Persistence/Repositories/DetachedAggregate.cs:7` and
`src/TaskPilot.Infrastructure.Impl/Persistence/Repositories/Agents/RefinementRoundRepository.cs:22` say a detached aggregate would
save `WHERE Version IS NULL`. With a `uint` it is `WHERE xmin = 0`, as `DetachedAggregateUpdateTests.cs:15` already says. The
guard still works.

Suggested fix: use the test's wording in both comments.

### No finding

- `Persistence/Conventions/AggregateRootConvention.cs:29`: all 8 production roots (`ActivityEntry`, `AgentRun`, `AiProviderConfig`,
  `Project`, `RefinementRound`, `TaskItem`, `Team`, `User`) get the `uint` token. `PostgresModelTests` asserts 9 entity types, with
  `RepositoryLink`, mapped to `xmin`.
- `Persistence/Configurations/Projects/RepositoryLinkConfiguration.cs:41`: the link has its own version. The live test
  `TheLinkAndItsProjectHaveSeparateVersionsAndDoNotConflict` proves it in both directions.
- `Persistence/EfUnitOfWork.cs:72`, `:93`, `:119`: implicit `uint` to `long` widening, `checked((uint)expectedVersion)`, and
  `PostgresErrorCodes.UniqueViolation`. The out-of-range cases are tested. `TaskWriteGuard` compares the client's value first, so an
  `If-Match` above `uint` is a 412 and not an overflow.
- `TaskItem`: every public method that changes state sets `UpdatedAt`, including the comment, link, attachment, checkpoint and
  summary methods.
- `AgentRun.RecordStage`: every outcome also changes the run row (`NextStage`, a cycle counter or the status). `Succeed` writes the
  proposal together with the status. `RepositoryLink` replaces its branches only together with its sync state or URL.
- ADR 0070: the expected version is still the original value of the token inside the UPDATE, so check and write are one statement.
  `OfManySimultaneousWritersExactlyOneWins` (8 writers) passed. The web client has no code that orders or increments versions.

## (b) D4 - UTC

No finding.

- `Persistence/Conventions/ModelConfigurationBuilderExtensions.cs:32` applies `UtcDateTimeOffsetConverter` to every `DateTimeOffset`
  of the model. `EveryTimestampIsWrittenInUtcWithMillisecondPrecision` checks every mapped property, complex types included.
- In the running database every timestamp column of the four schemas is `timestamp(3) with time zone`.
- `DateTimeOffset.Now`, `DateTime.Now` and `GetLocalNow`: no use anywhere in `src`. All clocks are `GetUtcNow()` or `UtcNow`.
- The only non-UTC source found is `src/TaskPilot.Infrastructure.Impl/Git/RepositoryCloneStore.cs:350` (`tip.Committer.When`), which
  feeds only `RepositoryBranch.LastCommitAt`. The documented behaviour change is limited to that field. Sorting and the equality used
  by `ReplaceBranches` compare instants, so they do not change.

## (c) D5 - case sensitivity

### C1 - Test name wider than its assertions (nitpick)

`src/TaskPilot.Api.Tests/Infrastructure/PostgresPersistenceTests.cs:195` `ProjectsAndMembersAreListedAlphabeticallyWhateverTheCase`
asserts only the project list. `ws0-report.md` says so, but the test does not. `Users.DisplayName` uses the same collation.

Suggested fix: assert `ListMembersAsync` too, or drop "AndMembers" from the name.

### No finding

The audit is complete. Unique indexes, from the configurations and from `pg_indexes`:

| Unique index | Human-entered text? | Covered |
|---|---|---|
| `Teams.Name` | yes | `status.md`: ICU `case_insensitive` |
| `Users.Email` | yes | `status.md`: `Email.cs:22` lower-cases |
| `Projects.Key` | yes | `status.md`: `ProjectKey.cs:19` accepts only A-Z |
| `RepositoryBranches` primary key (link, `Name`) | from Git | `status.md`: `"C"` |
| `RepositoryLinks.ProjectId`, `TaskItems (ProjectId, Number)`, `TaskLinks (source, target, type)`, `RefinementRounds (task, number)`, `ChangeProposals.AgentRunId`, `AgentRuns` active run | no | `contract.md`, D5 lead note |

- Lookups by text in LINQ: team name, email (2), project key and token hash. Nothing else; there is no `LIKE`, `ToLower` or text
  search in SQL. `UserReadStore.cs:40` sorts in memory with `OrdinalIgnoreCase`, as before.
- `ATeamNameThatDiffersOnlyInCaseIsTaken` does exercise ICU on a real server: the lookup, the accent-sensitive case and the unique
  index. `TeamNamesAreUniqueUnderACaseInsensitiveCollation` only inspects the generated script; it is not proof by itself.
- In the running database `case_insensitive` is ICU, nondeterministic, `und-u-ks-level2`.

## (d) Init path from an empty volume

No finding, with a reduced check. **`docker compose down -v` was skipped**: the stack belongs to the lead's checkout, not to this
worktree, and phase 6 needs a fresh run anyway. The empty-volume start therefore relies on the lead's phase 2 record in `status.md`.
Verified here without changing the stack:

- `taskpilot-db-init-1` exited 0. Its mounted `010-schema.sql` is identical to the one reviewed, and that file is identical to a fresh
  `dotnet ef` script. This was a run on an existing volume or an empty one; the log does not tell which.
- `postgres`, `rabbitmq`, `api`, `worker` and `web` are healthy. `/health` answers 200.
- 22 tables: identity 4, projects 4, tasks 8, agents 6. History has the single row `InitialPostgres`. The hand-written
  `FK_TaskItems_Users_AssigneeUserId` exists.
- Login with the bootstrap admin of `.env` answers 200, also with the email in upper case.
- The 12 live tests each migrated an empty database through EF, which covers the migration but not the `db-init` script.

The lead should still run `down -v` and `up --build -d --wait` once in phase 6.

## (e) SQL Server leftovers

The sweep covered all tracked files except the orchestration folder and lock files, with the brief's pattern plus `T-SQL`, `1433`,
`2601`, `2627`, `TrustServerCertificate`, `Latin1_`, `uniqueidentifier`, `tinyint`, `varbinary`, `DATEDIFF`, `GETUTCDATE` and `dbo`.
The lock files have no SqlServer or SqlClient package.

### E1 - Wrong D5 summary in the notes for the report (non-blocking)

`docs/orchestration/postgres-migration/status.md:199` tells Pablo that the database section documents "`lower()` uniqueness notes from
D5". ADR 0155 rejected `lower()`; the team name uses a nondeterministic ICU collation. Copied as is, the TFG report would be wrong.

Suggested fix: "the `"C"` collation of branch names and the case-insensitive ICU collation of team names (D5, ADR 0155)".

### E2 - SQL Server connection string in a unit test (nitpick)

`src/TaskPilot.Api.Tests/Infrastructure/Ai/LlmClientFactoryTests.cs:220` configures
`Server=.;Database=x;Trusted_Connection=True;TrustServerCertificate=True`. The test passes because it only registers services and
never opens a connection. The lead's pattern could not match it.

Suggested fix: `Host=unused;Database=unused`, as `PostgresModelTests` uses.

### E3 - Older ADRs in the present tense (nitpick)

Not amended and still naming SQL Server or its types: `docs/adr/0049:14`, `0061:8` and `:12`, `0063:8`, `0067:28`, `0074:21`, `0088:37`,
`0096:16`, `0107:63`, `0114:40`, `0116:51`, `:53`, `:93`, `:123`, `0125:27`. They are history, D11 does not ask to rewrite them, and
ADR 0157 replaces the choice.

Suggested fix: accept. If one is worth a line, it is 0061, which describes the current start order.

### E4 - Known gaps in `schema.md` are recorded only here (nitpick, pre-existing)

DECISION L8 leaves three missing columns and a stale type range in `docs/db/schema.md`, recorded only in `status.md`. A reader of
`schema.md` cannot know.

Suggested fix: accept, or add one line to `schema.md` in the later pass that L8 proposes.

### No finding

Compose files, `.github/`, `db/`, `docs/dev`, `docs/architecture`, `docs/db`, `README.md`, `.env.example` and `web/` are clean. What
remains there or in code is intentional: the upgrade note in `docs/dev/running-locally.md:106-108`, and comments that compare with the
old behaviour in `ModelConfigurationBuilderExtensions.cs:12` and `:30` and `InitialPostgres.cs:1037`.

## Verdict

- (a) D2 concurrency: 3 findings (A1, A2 non-blocking; A3 nitpick)
- (b) D4 UTC: CLEAN
- (c) D5 case sensitivity: 1 finding (C1 nitpick)
- (d) Init path: CLEAN, but the empty-volume start was not repeated
- (e) SQL Server leftovers: 4 findings (E1 non-blocking; E2, E3, E4 nitpicks)
