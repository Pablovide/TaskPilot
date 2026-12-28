# WS0 report: foundation of agent delivery

## Summary

The domain, ports, database, API contract and documents of the delivery are in place, and every named test exists and passes. **Nothing
delivers yet**: no production code creates a delivery, and the ports have no adapter. With agent push off, the only visible changes are the
new response fields and the removed approval operation (it always answered 501). No push and no write to a Git service took place.

## Files

- `Domain.Contracts`: `Agents/Deliveries/**`, `Common/Ids/AgentDeliveryId.cs`, `Common/Messaging/{DeliverAgentRun, IAgentDeliveryDispatcher,
  AgentDeliveryMessaging}.cs`, `Tasks/Queries/BoardDeliveryReadModel.cs` (new); errors, `Project`, `RepositoryLink`, `ActivityType`,
  `IPostCommitMessages`, `TaskCardReadModel` (changed).
- `Domain.Impl`: `ProjectRepositoryService`, `ProjectRepositorySnapshot`, `AgentRunActivityData`.
- `Infrastructure.Impl`: configuration, repository, migration `20261227212414_AgentDeliveries`, snapshot, `PostCommitMessages`,
  `UnavailableAgentDeliveryDispatcher`, registrations, `GitOptions` (see the last section).
- `Api`: `AgentRunDeliveryDto`, `BoardDelivery`, their mappings, repository link DTOs, both controllers; `ProposalApproval.cs` removed.
- `db/init/010-schema.sql` (106 lines added, none removed), `docs/api/**`, the JSON fixture, `docs/db/schema.md`,
  `docs/domain/domain-model.md`, ADR 0164 and the header of 0009.

## Ports for the next streams

**WS1, writer**
- `IRepositoryWriter.ReadHeadAsync(RepositoryPushTarget)` gives a `RepositoryBranchHead`.
  `PushAsync(RepositoryPushRequest, saveCommit, ct)` gives the `CommitSha`, also when it was already pushed. Call `saveCommit` before the push.
- `IDeliveryChangeBuilder.BuildAsync(AgentRun, ProjectId, ct)` gives the net `DeliveryChange` list; it belongs in `Domain.Impl`.
- Refuse CI files with `CiPaths.IsCiFile`. The timeout is `GitOptions.PushTimeout`. `CommittedAt` must be converted to UTC (spike, answer 6).

**WS2, pull requests**
- `IPullRequestClient.Supports(RepositoryUrl)` and `EnsureAsync(PullRequestRequest)`, which gives a `PullRequestReference`. The request holds all
  data for the body.

**WS1 and WS2**
- Return failures as `AgentDeliveryFailures.ToError(code)`. The caller reads them with `TryGetFailure`; `KeepsPushed` and `EndsAsFailed` say
  where a code leads.

**WS3, flow**
- Replace `UnavailableAgentDeliveryDispatcher` (it throws `NotSupportedException`) with the RabbitMQ one; add consumer and sweep
  (`GetStaleAsync`, `AgentDeliveryTiming`).
- Create: `AgentDeliveryRules.ShouldDeliver`, `CommitSubject.Create`, `AgentDelivery.Create`, then
  `IPostCommitMessages.Add(DeliverAgentRun)` in the same unit of work.
- An attempt that was already started and arrives again is a lost one: call `Interrupt`, then send the message of the next attempt.
- Rules to call: `CheckBranch`, `CheckNewRun` (with `GetLatestByTaskAsync` and `GetLatestPushAsync`), `CheckRetry`.
- Activity types 23 and 24: `AgentRunActivityData.Delivered` and `DeliveryFailed`, from the event `AgentDeliveryStatusChanged`.
- Fill `delivery` in the run responses (optional parameter of the mapping) and `TaskCardReadModel.Delivery` in `BoardReadStore`; both are null today.
- Implement `RetryAgentRunDelivery` (501 today) and move it from the pending list to the covered list in `AuthorizationParityTests`.

**WS4, web**
- `allowAgentPush` on the repository link (absent in an update = unchanged), `delivery` on the run, `delivery` on the board card,
  `RetryAgentRunDelivery`. `web/` was not touched.

## Decisions implemented

G1, G2, G3 (rules only), G4 (ports only), G7; C3, C4, C6, C7, C9 (rules), C11, C12, and C14, C15 with the CI path rule, which arrived by
coordinator mail during the work. For WS3: C5 and C8. Not touched: G5, G6, G8, C10, C13.

## Tests added

- Aggregate: `DeliveryStartsPendingWithTheFrozenSubject`, `DeliveryFollowsPendingPushedDelivered`, `DeliveryRefusesInvalidTransitions`,
  `DeliveredWithoutPullRequestNeedsAnUnsupportedHost`, `FailedPullRequestKeepsPushed`, `ConflictIsFinal`,
  `ManualRetryAddsAnAttemptAndResetsTheAutomaticCount`, `ThirdInterruptedAttemptFails`, `AStaleDeliveryIsNotInProgress`.
- Values: `CommitSubjectIsOneCleanLineOfAtMost72Characters`, `CiPathsAreRecognisedAtAnyDepthAndCase`.
- Permission: `EnablingPushWithoutACredentialIsRefused`, `ChangingTheUrlTurnsPushOff`, `RemovingTheCredentialTurnsPushOff`,
  `ANewAuthorityWithAKeptTokenTurnsPushOff`, `ExistingLinksDoNotAllowPush`, `ChangingOnlyTheAgentPushSwitchIsSavedWithoutASync`.
- Rules: `TheDefaultBranchIsRefusedOnlyWithPushEnabled`, `HandoverIsRefusedWhileADeliveryIsInProgress`,
  `HandoverIsRefusedWhileThePushedCommitIsNotSynced`, `AnotherBranchIsNotRefused`, `NothingIsRefusedWithPushDisabled`.
- Live PostgreSQL: `ADeliveryRoundTripsThroughPostgres`, `TheDatabaseRefusesInconsistentDeliveries`, `OneDeliveryPerRun`.
- API: `RepositoryLinkApiRoundTripsAllowAgentPush`, `ApprovalOperationIsGone`.
- Also the test classes `AgentDeliveryMessagingTests`, `AgentDeliveryActivityDataTests` and `DeliveryMappingTests`.

### Existing tests changed

| Test class | Change | Reason |
|---|---|---|
| `EntityConventionTests` | `AgentDelivery` is a known root | new aggregate |
| `IdConventionTests` | 19 to 20 ids | `AgentDeliveryId` |
| `StronglyTypedIdTests` | one more id | same |
| `ActivityTypeTests` | 23 to 25 members, renamed, two rows | types 23 and 24 |
| `DependencyConventionTests` | `Agents.Deliveries` may use Tasks and Projects | the rules read the link and task ids |
| `ProjectRepositoryServiceTests` | two positional tokens became `ct:` | new parameter before the token |
| `QueueRepositorySyncOnTaskDoneTests`, `ActivityHandlersDispatchTests`, `DoneMovePipelineTests` | fakes implement the new members | interface grew |
| `PostCommitUnitOfWorkTests` | same, and expects `DeliverAgentRun 3` | the new message is sent after the commit |
| `GitOptionsTests` | push timeout default; 0 and 301 invalid | new option |
| `PostgresModelTests` | 9 to 10 versioned types; migration name | new table and migration |
| `AuthorizationParityTests` | pending: approval replaced by `RetryAgentRunDelivery` | G7 |
| `PostgresPersistenceTests` | fake dispatcher; `OfManySimultaneousWritersExactlyOneWins` picks a task that is not Done | the second is a flake, below |

The flake: an unordered query sometimes picked a Done task, which refuses edits. The query does not involve this work. It failed in two
earlier runs here; with the filter its neighbour already uses it passed 10 of 10, and again in the final run.

## ADRs

0164 (Accepted, supersedes 0009).

## Verification

From `src/` unless noted.

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --no-restore --verify-no-changes` | exit 0 |
| `dotnet test TaskPilot.Domain.Tests -c Release --no-build` | 2658 passed, 0 failed, 0 skipped |
| `dotnet test TaskPilot.Api.Tests -c Release --no-build` | 961 passed, 0 failed, 35 skipped |
| the same with `TASKPILOT_PG_TEST` and `--filter Category=LiveSql` | 17 passed, 0 failed, 0 skipped |
| `redocly lint docs/api/openapi.yaml` (root) | valid |
| `redocly bundle`, yaml and json (root) | identical to the committed files |
| `db/init/010-schema.sql` twice on an empty database | both succeed; 3 migrations, 23 tables |
| the same twice on the schema of 51fc462 with a project, link, task, run and activity entry | rows unchanged (values and `xmin`), `AllowAgentPush` false, 0 deliveries |

The two test projects ran as separate commands, not as one `dotnet test TaskPilot.slnx`. Of the 35 skipped, 17 are the PostgreSQL tests of the
next row. The throwaway PostgreSQL container is removed; it had no volume.

**Not run:** the other 18 skipped tests, which are opt-in and need a live model provider or a public repository; the web checks; the compose stack.

## DECISION items

All are in ADR 0164.

- A URL change turns agent push off even if the same request sends `true`; allowing it again is a request of its own.
- Turning push on without a stored token refuses the whole request. A change of the switch alone queues no sync.
- A lost message counts as an attempt.
- `CheckRetry` answers `PushNotEnabled` when the project is linked to another repository by now.
- A delivery whose branch is the default branch may be created, and must fail visibly in the Worker.
- `RepositoryLinkId` has no foreign key.
- `Git:PushTimeoutSeconds`: default 120, 1 to 300. The longest attempt is three pushes, one sync, 60 s for the pull request and 120 s margin.

## Requests outside owned files

Changed by me outside the owned list; please review:
- `GitOptions.cs` (`PushTimeoutSeconds`, `AddAgentDeliveryTiming`) and one line in `InfrastructureServiceCollectionExtensions.cs`: the staleness
  rule needs the timeout in the Api and the Worker.

Not changed:
- `docs/adr/README.md`: rows for 0164 and 0165, status of 0009.
- `docker-compose.yml`, `.env.example`: `Git__PushTimeoutSeconds`.
- `docs/domain/activity.md`: types 23 and 24, and its range "0..22".
- `ChangeProposal.cs`: its comment says nothing in TaskPilot applies the patch; untrue once WS3 is in.
- `TaskPilot.Domain.Impl.csproj`: `InternalsVisibleTo` for the tests. `AgentRunActivityData` is internal, so its tests use reflection.
- `web/src/lib/api/types.ts`: the new fields (WS4).
- Risk for WS3: with the largest sync timeout (1500 s) a delivery attempt can pass RabbitMQ's 30 minute consumer timeout. The defaults do not.
