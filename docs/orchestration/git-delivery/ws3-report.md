# WS3 report: delivery flow

## Summary

A succeeded pipeline run now gets a delivery, and the Worker takes it to a pushed commit and a pull request. A crash at any point ends with
one commit and one pull request, or with a visible failure. With agent push off nothing changes. The flow is proven against in-memory hosts and
a real PostgreSQL. **It cannot run in the Worker until WS2 registers `IPullRequestClient`**: until then every delivery message goes to
`agent-deliveries.dlq`. No push took place and no credential was used. `feat/git-delivery` @ 77f9d59 (the writer of WS1) is merged into this branch.

## Files

- `Domain.Impl/Agents/Deliveries`: `CreateDeliveryOnRunSucceeded`, `AgentDeliveryService`, `AgentDeliverySweep`, `RetryAgentRunDeliveryService`,
  `NewRunDeliveryCheck`, `AgentDeliveryQueries`, their result types and `AgentDeliveryServiceCollectionExtensions` (new).
- `Domain.Impl/Tasks/Activity/AgentDeliveryActivityHandler` (new); `AgentHandoverService`, `RetryAgentRunService` (changed).
- `Infrastructure.Impl/Messaging`: `RabbitMqAgentDeliveryDispatcher` (new), the queue in `RabbitMqConnection`, the registration.
  `UnavailableAgentDeliveryDispatcher`, the placeholder of WS0, is deleted. `Queries/BoardReadStore` (changed).
- `Worker`: `AgentDeliveryConsumer`, `AgentDeliverySweeper` (new), `AgentWorkerServiceCollectionExtensions` (changed).
- `Api`: `AgentRunsController`.
- Docs: ADR 0168, `state-machines/agent-delivery.md` (new); `messaging.md`, `agent-run.md`, `activity.md`, `rule-coverage.md`, header notes of
  0127, 0141, 0160.

Edited outside the owned list, one or two lines each, because the build or a parity test needs them: `DomainServiceCollectionExtensions` (the
registration), `ProjectAccessCoverage` and `ProjectAccessCoverageTests` (the new operation), `AuthorizationParityTests` (its pending entry is gone).

## Decisions implemented

G1, G3, G7; C5, C6, C7, C8, C9, C15; the calling side of C4 and C13.

**Hand-over dialog.** No field is missing. "Delivering" comes from `delivery.status` in `ListTaskAgentRuns`, "syncing" from the link's
`syncStatus` and `lastSyncedAt`. `pushedAt` is not in the API, so only the 409 is exact; the dialog can show the wait but not compute it.

**Run list.** `ListTaskAgentRuns` fills `delivery` for the whole page with one query, as `GetAgentRun` does for one run.

## Tests added

Every named test of the brief exists and passes.

- `DeliveryCreationTests` (Api.Tests): `ASucceededRunCreatesADeliveryAndAMessage`, `NoDeliveryWithPushDisabled`, `NoDeliveryWithoutALink`,
  `NoDeliveryForAnArchivedProject`, `NoDeliveryForAnalystOrFailedRuns`, `MinimalAndFullRunsBothDeliver`, `TheTaskMovesToReviewWithADelivery`.
- `DeliveryFlowTests` (Api.Tests): `ALostMessageIsRepublishedByTheSweep`, `ADeliveryRunsToDelivered`,
  `AnUnsupportedHostEndsDeliveredWithoutAPullRequest`, `ACrashAtEveryPointEndsWithOneCommitAndOnePullRequest` (6 points),
  `ARedeliveryOfAFinishedDeliveryDoesNothing`, `TwoDeliveriesAtOnceHaveOneWinner`, `ThreeInterruptedAttemptsEndFailed`,
  `AShutdownDoesNotFailTheDelivery` (3 points), `EveryPreconditionIsCheckedAgain` (7 changes, each before and during the push),
  `PushedQueuesASync`, `ASyncThatStartedBeforeThePushDoesNotCount`, `ALostProjectRaceIsRetried`, `AFailedPullRequestIsRetriedWithoutAPush`,
  `OneActivityEntryPerFinalState`, `NoTokenInLogsRowsMessagesOrResponses` (success and failure), `ABaseThatIsMissingOnceIsReadAgain`.
  Extra: `AWorkerThatLostItsAttemptWritesNothingMore`, `AQueuedSyncIsUsedForThePushToo`, `ASlowPullRequestServiceIsAFailureWithACode`,
  `NoPullRequestAfterAFailedPush`, `AProblemOfThisMachineIsAnInterruptedAttempt`.
- `PostgresDeliveryFlowTests` (live PostgreSQL): `TheBoardQueryCountDoesNotGrowWithCards`. Extra: `TheFlowRunsOnPostgresThroughACrash`,
  `ALostProjectRaceOnPostgresIsRetried`.
- `DeliveryPreCheckTests` (Domain.Tests): `ConflictIsNotRetryable`, `RetryOrderOfErrors`, `RetryIsRefusedWhileARunIsActive`,
  `HandoverAndRunRetryAreRefusedWhileDelivering`, `HandoverAndRunRetryAreRefusedWhileSyncingTheCommit`, `AFailedSyncLeavesAWayOut` (3 ways),
  `ADeadDeliveryDoesNotLockTheTask`, `TheDefaultBranchIsRefusedAtHandoverAndRetry`, `WithPushOffHandoverAndRetryAreUnchanged`. Extra:
  `AFailedDeliveryIsRetriedWithANewMessage`, `ALostSaveOfARetryIsCheckedAgain`.
- `AgentDeliveryHttpTests` (Api.Tests): `TheRunListCarriesDeliveriesInOneQuery`. Extra: `ARunCarriesItsDelivery`,
  `ADeliveryRetryAnswers202WithItsHeadersAndSendsTheNextAttempt`, `ADeliveryRetryIsRefusedWithTheCodesOfTheContract`.
- `ActivityHandlerScanTests.AgentDeliveryStatusChangedHasItsActivityHandler`.

The canary is the stored cipher text, because the flow never holds the plain token; only the writer and the client decrypt it.

### Existing tests changed

| Test | Change | Reason |
|---|---|---|
| `HandoverFixture`, `AgentHandoverServiceTests`, `RetryAgentRunServiceTests` | the services get `NewRunDeliveryCheck`; no assertion changed | new constructor parameter |
| `AgentApiHarness` | registers the delivery services | new constructor parameters |
| `ProjectAccessCoverageTests` | `RetryAgentRunDelivery` added to the expected list | the operation is implemented |
| `AuthorizationParityTests` | pending entry of `RetryAgentRunDelivery` removed | the operation is implemented |

## ADRs

0168 (Accepted). 0127, 0141 and 0160 are marked as amended by it.

## Verification

From `src/`, after the merge and all changes:

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test TaskPilot.Domain.Tests -c Release --no-build` | 2690 passed, 0 failed, 0 skipped |
| `dotnet test TaskPilot.Api.Tests -c Release --no-build`, with `TASKPILOT_PG_TEST` | 1133 passed, **1 failed**, 18 skipped |
| the same suite again, as `Infrastructure.Git` and the rest in parallel | 440 passed, 3 skipped; 694 passed, 15 skipped; 0 failed |

- The one failure was `ProcessRunnerTests.ProcessRunnerKillsTreeOnCancellation`, a Claude Code CLI test with fixed waits that this work does not
  touch. The class then passed three times on its own and once in the second full run. I did not look for its cause.
- The live SQL tests used a throwaway `postgres:17-alpine` container of mine on loopback, now removed. The 18 skipped tests need Ollama, the
  Claude Code CLI or a public repository.
- `AgentDeliveryConsumer` has no automated test, because no test project references the Worker. Before the merge I ran the built Worker once
  against throwaway RabbitMQ and PostgreSQL containers: both queues were declared, a payload that is not JSON went to the DLQ, and a valid
  message whose services could not be resolved made three passes and went to the DLQ.

Not run: a successful delivery through the real broker, the real writer inside the flow, the web, the compose stack, and `dotnet test` on the
solution as one command (its two test projects ran separately).

## DECISION items

All are in ADR 0168.

- The re-check also refuses the delivery's target branch and a host that left the allow-list, and it runs again before the pull request.
- A queued sync gets no second message, but its row is still written, so a sync that starts at that moment is noticed.
- Pushed is saved on rows loaded after the push, up to five times.
- Lost messages, crashes and exceptions all count as attempts.
- The consumer makes three passes and then dead-letters; the sweep recovers the delivery.
- The gate of the consumer is per process. A redelivery after RabbitMQ's 30 minutes waits for the first handler and is then ignored.
- `BaseNotAvailable` is believed only after a second build, three seconds later.

Known limits, also in the ADR: a person who pushes on top between a crash and the next attempt, and a new run started after an unrecorded
push went stale, both end as `Conflict`. A message that waits longer than `StaleAfter` in the queue counts as a lost attempt.

## Requests outside owned files

- **WS2 or lead**: register `IPullRequestClient` in the Worker's `Program.cs`. Nothing is delivered without it.
- **Lead**: the row of ADR 0168 in `docs/adr/README.md`, the "amended" notes of 0127, 0141 and 0160 there, and `agent-delivery.md` in
  `docs/architecture/README.md`.
- **Lead**: `ChangeProposal.cs` still says that nothing in TaskPilot applies the proposal.
- **Lead**: a test project that may reference `TaskPilot.Worker`, for the consumer. It needs a `*.csproj` change.
- **WS5**: one delivery through the real broker, and a stop of the Worker during a push.
