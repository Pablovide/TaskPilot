# WS0 report - Foundation: domain, ports, messaging contract, API contract

Agent: Claude Code. Branch `Pablovide/feat-git-repositories-ws0`, from `feat/git-repositories` at 5ce5997. Not pushed.

## Summary

Everything WS1-WS5 consume is in place: the https-only `RepositoryUrl`, keep/replace/clear for the credential, the sync state
machine with the branch snapshot, the ports, the `repository-sync` queue with its publisher, `GitOptions` and the clone locator
seam, the EF mapping (no migration: lead), the two new 501 actions, and the API contract at 66 operations. No application
service, clone store, context adapter or screen was built.

**Read "Notes for WS1, WS2 and WS3" below before starting those workstreams.**

## Files

| Area | Files |
|---|---|
| Domain, `Projects/Projects` | changed `Project`, `RepositoryLink`, `RepositoryUrl`; new `SyncStatus`, `SyncTransition`, `CommitSha`, `RepositoryBranch`, `RepositoryCredentialUpdate`, `RepositorySyncFailure`, `RepositorySyncFailures`; `Projects/ProjectErrors` |
| Domain, `Projects/Repositories` (new folder) | `IRepositoryUrlPolicy`, `IRepositoryCloneStore`, `RepositorySyncTarget`, `RepositorySyncOutcome` |
| Domain, `Agents/Llm` | changed `IRepositoryContextProvider`, `RepositoryContextRequest`, `RepositoryContextResult`; new `RepositoryContextFile`, `ITokenEstimator`, `CharacterTokenEstimator` |
| Domain, `Common/Messaging` | new `RepositoryMessaging`, `SyncRepository`, `DeleteRepositoryClone`, `IRepositorySyncDispatcher` |
| Infrastructure | new `Git/GitOptions` (with `AddGitOptions`), `Git/IRepositoryCloneLocator`, `Messaging/RabbitMqRepositorySyncDispatcher`; changed `RabbitMqConnection` (topology), `MessagingServiceCollectionExtensions`, `InfrastructureServiceCollectionExtensions` (one using, `.AddGitOptions`), `Persistence/Configurations/Projects/RepositoryLinkConfiguration` |
| Api | `ProjectRepositoryController` (two 501 actions), new `Contracts/Projects/RepositoryBranchDto`, `RepositoryBranchList` |
| Contract and docs | `docs/api/{openapi.yaml, modules/projects.yaml, conventions.md, coverage.md, flows/repository-link.md, dist/openapi.bundled.yaml}`, the Api.Tests JSON fixture, `docs/domain/domain-model.md`, `docs/db/schema.md`, ADR 0009 (amended), ADR 0036 (status line), ADRs 0103-0105 |

## Decisions implemented (G/C ids)

G1 (contract and routes only), G2 (domain syntax, `IRepositoryUrlPolicy` port), G3 (`RepositoryCredentialUpdate`; unlink
discards), G4 (state, commands, fixed messages, messages, queue and publisher; services and consumer are WS1/WS2), G5 (port
and delete message only), G7 (port reshape and estimator), G8 and G9 (contract, error table, ADR 0009, parity 66), G13
(convention test). C1 (ADRs 0103-0105), C6, C7 (domain and EF), C8, C11 (infrastructure tests in Api.Tests).

## Tests added

- Domain: `RepositoryUrlTests` rewritten; `ProjectRepositoryLinkTests` (keep, replace, clear, change flag, unlink discards);
  new `ProjectRepositorySyncTests` (transitions, stale link id, unlink, relink, superseded sync, update resets, snapshot
  order, case, cap with the default branch), `RepositorySyncFailuresTests`, `CommitShaTests`,
  `ProjectRepositoryErrorsTests` (one per new error), `RepositoryContextRequestTests`, `CharacterTokenEstimatorTests`,
  `RepositoryMessagingTests`; `DependencyConventionTests.NoDomainProjectReferencesLibGit2Sharp`.
- Changed: `PortConventionTests.DomainContainsNoRepositoryImplementations` exempts the `SyncRepository` message, whose
  contract name ends in "Repository"; `LlmContractTests` uses the new request and result.
- Api.Tests: parity at 66 (41 ProjectAccess, six pending); `RepositoryLinkMappingTests` (generated schema, cascade, change
  tracking of a snapshot replacement); `GitOptionsTests`.

## Verification

| Command or check | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean |
| `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 1637 passed; Api.Tests 425 passed, 10 live skipped; 0 failed |
| `npx @redocly/cli@latest lint docs/api/openapi.yaml` (and `modules/projects.yaml`) | valid, 0 errors, 0 warnings |
| bundle YAML + JSON after the last contract edit | regenerated; the JSON fixture is byte-identical to a fresh bundle |
| Runtime `/openapi/v1.json` (Api started in Development) against the fixture | 66 / 66, no missing or extra operation, same methods and paths. Only difference: stubs declare `501` at runtime (as before this change) |
| One-off round trip on SQL Server LocalDB, scratch database, dropped afterwards (test not committed) | passed: save, snapshot replaced with the same key, `fix` and `Fix`, URL change clears, unlink cascades |
| `web/`: `npm ci`, `npm run lint`, `npm run typecheck`, `npm run build` | passed; no web file touched, so the colour / arbitrary-value grep has nothing to check |
| Playwright (with and without profile `ai`) | NOT RUN: no migration exists until the lead adds it, so a stack built from this branch has a model without its schema; a `taskpilot` compose stack that WS0 did not start was running and was left untouched |
| Publish to a real broker | NOT RUN: the only broker on this machine belongs to that running stack |

## DECISION items

| What | Why | Rejected |
|---|---|---|
| User info, query, fragment -> existing `Projects.RepositoryUrlInvalid` (message updated) | the brief allows existing or new; no client needs to tell them apart | a new code; stripping them |
| A string without ':' is invalid, scp-like is scheme-not-allowed | same answer on Windows and Linux | relying on `Uri` for Unix paths |
| New `Projects.CommitShaInvalid`; new `CommitSha` value object | head and branch shas are validated once | raw strings |
| `Projects.BranchNotFound` is kind NotFound; no operation returns it | only the context provider uses it | Validation |
| Sync commands return `SyncTransition` (Applied / Stale) | stale is acked, not an error | success-without-change; a failure |
| `Record*` also need status `Syncing` | drops the report of a sync that an update superseded | link id guard only |
| `MarkSyncQueued` / `MarkSyncStarted` apply from every state | redelivery and duplicates; "do not queue twice" is the service's rule | domain refusal |
| `UpdateRepositoryLink` returns `Result<bool>` (something changed) | WS1 publishes only then (G4) | WS1 comparing old values itself |
| New URL resets all sync data; new branch drops only `HeadCommit`; new credential drops nothing | see ADR 0103 | resetting on every change (branch list would 409 after a token change) |
| `RecordSyncFailed` takes `now` but does not store it | `LastSyncedAt` is the last success | overwriting it; a new column |
| The 500 cap always keeps the default branch | the branch list and G12 expect it | a pure newest-500 cut |
| Branches are an owned collection, PK `(RepositoryLinkId, Name)`, `Latin1_General_100_BIN2` | auto-loaded, so replacement deletes rows; git names are case-sensitive | `HasMany` with includes; default collation |
| One queue, two contracts, AMQP `type` property | ADR 0104 | intent field; second queue |
| `RepositorySyncFailures.ToError` / `TryGetFailure` (code `RepositorySync.<member>`) | typed failure through `Result` | a second result type |
| Request limits: budget <= 200000, <= 100 hints; invalid branch is `Common.BranchNameInvalid`, the rest `Llm.InvalidRequest`; empty `ProjectId` refused | bounded input | no limits |
| `RepositoryContextResult.Commit` is a string | the Agents module may not depend on Projects | moving `CommitSha` to Common |
| Invalid `Git` settings fail startup; default clone root is under the temp folder | fail closed | silent fallback |
| Branch list not paginated | capped at 500 | cursor pagination |
| Sync and Branches are `x-moscow: should` | on top of the `must` link and read | `must` |
| One `RepositoryLinkRequest` schema for link and update; `credentials` nullable, no `minLength` | smallest change to express keep / clear | two schemas |
| The two stubs are in `ProjectRepositoryController`, not `ProjectsController` | that is where the four repository actions are | splitting the resource over two controllers |

Deviation from the file list: the brief names `ProjectsController.cs` (previous row). ADR 0036 got a "Superseded by 0103"
status line. The two new response DTOs were needed for the stub signatures; WS1 owns them from here. The three test files
under `Api.Tests/Infrastructure/` and `Api.Tests/Auth/` are outside WS2's `Infrastructure/Git/` folder on purpose.

`G9` asked to remove `501` from the four operations in the contract: the contract declared none. The runtime attributes stay
while the actions are stubs (WS1 removes them).

## Notes for WS1, WS2 and WS3

**WS1**
- `RepositoryLinkDto` and `RepositoryLinkRequest` are NOT updated yet. The DTO needs `syncStatus`, `lastSyncError`,
  `headCommit`, `repositorySizeBytes`. The request must drop `MinimumLength = 1` on `credentials` and tell an omitted
  property (Keep) from `null` / `""` (Clear); a plain `string?` cannot. On Link, omitted, null and empty all mean none.
- Link: `LinkRepository`, then `MarkSyncQueued(link.Id)`, save, publish. Update: when the returned bool is true,
  `MarkSyncQueued`, save, publish. When `RepositoryCredentialUpdate.Replace` is used the result is always "changed"
  (a new ciphertext every time).
- New errors need their field mapping (`errors.url`) for the 400s.
- **A publish that fails after the commit leaves the link `Queued`, and the idempotency rule then never publishes it
  again.** There is no sweep. Handle it: for example, on a dispatcher exception `MarkSyncStarted` +
  `RecordSyncFailed(NetworkError)` and save (the domain only accepts a failure from `Syncing`), so "Sync now" works again.
- Move the six ids from `PendingProjectAccess` to `ProjectAccessCoverage` and remove the `501` attributes.

**WS2**
- Order: `MarkSyncStarted` (Stale -> ack), save, then the URL policy check and the store; a refused host is
  `RecordSyncFailed(HostNotAllowed)`.
- **Reload the project after the store returns** (`DiscardChanges`, then `GetByIdAsync`) before `RecordSync*`. The stale
  guard only works on current data; `RepositoryLinks` has no concurrency token (ADR 0103).
- **When retries are exhausted and the message goes to the DLQ, record a failure first if you can**; otherwise the link
  stays `Syncing` and "Sync now" is refused until the link is updated or relinked.
- Dispatch on `BasicProperties.Type` (`RepositoryMessaging.SyncRepositoryType` / `DeleteRepositoryCloneType`).
- `RabbitMqConnection` has one shared channel, used by `AgentRunConsumer`. Channel dispatch is serial, so a long clone
  there would delay agent-run deliveries. Use your own channel (needs a small change to `RabbitMqConnection`: report it to
  the lead) or justify sharing.
- Connect with `Url.Value.AbsoluteUri`, not `ToString()` (display form, unescaped).
- Skip remote branch names that `BranchName.Create` rejects (git allows some that it does not, and names over 255).
- `AddGitOptions` is already called by `AddInfrastructure`; `GitOptions` offers `AllowedHostList`, `SyncTimeout`,
  `MaxRepositorySizeBytes`.

**WS3**
- Register `ITokenEstimator` -> `CharacterTokenEstimator` with the provider (C6).
- "Synced" is `RepositoryLink.HasSuccessfulSync` (a later failed or queued sync keeps the clone and snapshot). Do not use
  `HeadCommit`: it is null after a default-branch change.

## Requests for changes outside owned files

1. **Lead - migration and `db/init`:** `RepositoryLinks` gets `SyncStatus tinyint NOT NULL` (default 0 for existing rows)
   with `CK_RepositoryLinks_SyncStatus`, `LastSyncError`, `HeadCommit`, `RepositorySizeBytes`; new table
   `projects.RepositoryBranches` (binary collation on `Name`, PK, cascade FK).
2. **Lead - `docs/adr/README.md`:** index 0103-0105; mark 0036 superseded by 0103.
3. **Lead - `docs/domain/rule-coverage.md`:** P-11, P-13, P-14 name removed tests. P-11 ->
   `ProjectRepositorySyncTests.ANewUrlDropsEverythingTheLastSyncReported`, `ACredentialChangeKeepsTheLastSync`,
   `ANewDefaultBranchDropsOnlyTheHeadCommit`; P-13 -> `SuccessStoresHeadSizeBranchesAndTime`,
   `EveryCommandIsANoOpForAnUnlinkedLink`; P-14 -> `RepositoryUrlTests.CreateHttpsUrlSucceedsWhateverTheHost`,
   `CreateWithAnotherSchemeFailsWithSchemeNotAllowed`, `CreateInvalidUrlFails`.
4. **Lead - `docs/api/coverage.md`:** implementation-status flip after WS1.
5. **Lead - `docs/architecture/overview.md` / `README.md`:** mention the repository queue and ports (WS4 writes
   `messaging.md` and `git.md`).
6. **WS5:** `web/src/lib/api/types.ts` needs the new `RepositoryLink` fields and the branch types.
