# WS3 - Delivery flow (agent: Claude Code)

Read `docs/orchestration/git-delivery/shared-rules.md`, `contract.md` (G1-G3, G5, G7, all C ids) and `ws0-report.md` first; they are part of this brief. Then ADRs 0104, 0107, 0116, 0127, 0138, 0141, 0158-0161.
ADR: 0168 (delivery lifecycle, idempotency and recovery). WS1 (writer), WS2 (pull requests) and WS4 (web) work in parallel: use the ports of WS0 with fakes.

## You OWN

- `src/TaskPilot.Domain.Impl/Agents/Deliveries/**` except `DeliveryChangeBuilder.cs`; the pre-checks in `Handover/**` and `Retry/**`; activity handlers; the messaging adapter and the queue
  (`Infrastructure.Impl/Messaging/**`); `src/TaskPilot.Worker/**` (consumer, sweeper) except `Program.cs`; `AgentRunsController` and its mappings; the board and task read stores
  (`Infrastructure.Impl/Queries/**`); their tests.
- `docs/architecture/messaging.md`, `state-machines/**`, `docs/domain/activity.md`, `rule-coverage.md`, ADR 0168, header notes of 0127, 0141, 0160.

## Work

1. In-process handler on `AgentRunStatusChanged` (Pipeline, Succeeded): create the delivery in the same unit of work when the link has push enabled and the project is not archived; add the message to
   `IPostCommitMessages`. The task still moves to Review.
2. `AgentDeliveryService` (Worker): load everything again (C8), known commit first (C15), build changes (C14), push with the saved id (C4), record Pushed and queue the sync in one save (C5), then the
   pull request, then Delivered. Save after every external effect. A pull request is not tried after a failed push. Two instances of one message at once: the concurrency token decides, the loser stops.
3. Queue, dispatcher, consumer (as `RepositorySyncConsumer`: one at a time, resubscribe, dead letter for poison) and a sweep for stale deliveries, with the attempt rule of C7. The Worker stopping in the middle is
   not a failure of the delivery.
4. Pre-checks of C6 in hand-over and retry, at the places C6 names; `RetryAgentRunDelivery` (C9), 202 with `Location` and `Retry-After` like the other run operations.
5. Reads: `delivery` on the run, the card's `pullRequestUrl` and status in the board query, without a query per card. Hand-over dialog data: whatever the web needs to show "syncing" comes from fields
   that exist (`ws0-report.md`); if one is missing, say so.
6. Activity: `AgentChangesDelivered`, `AgentDeliveryFailed` (Failed, Conflict, and Pushed with a failure), one entry per final state of an attempt, no URL that is not https.
7. State diagram and sequence in the docs, with every crash point and what recovers it.

## Tests (named; a report that misses one is sent back)

`ASucceededRunCreatesADeliveryAndAMessage`, `NoDeliveryWithPushDisabled`, `NoDeliveryWithoutALink`, `NoDeliveryForAnArchivedProject`, `NoDeliveryForAnalystOrFailedRuns`, `MinimalAndFullRunsBothDeliver`,
`TheTaskMovesToReviewWithADelivery`, `ALostMessageIsRepublishedByTheSweep`, `ADeliveryRunsToDelivered`, `AnUnsupportedHostEndsDeliveredWithoutAPullRequest`,
`ACrashAtEveryPointEndsWithOneCommitAndOnePullRequest` (theory: before the id is saved, after it, after the push, after the save of Pushed, after the pull request, after the comment),
`ARedeliveryOfAFinishedDeliveryDoesNothing`, `TwoDeliveriesAtOnceHaveOneWinner`, `ThreeInterruptedAttemptsEndFailed`, `AShutdownDoesNotFailTheDelivery`, `EveryPreconditionIsCheckedAgain` (theory over C8),
`PushedQueuesASync`, `ASyncThatStartedBeforeThePushDoesNotCount`, `ALostProjectRaceIsRetried`, `AFailedPullRequestIsRetriedWithoutAPush`, `ConflictIsNotRetryable`, `RetryOrderOfErrors`, `RetryIsRefusedWhileARunIsActive`,
`HandoverAndRunRetryAreRefusedWhileDelivering`, `HandoverAndRunRetryAreRefusedWhileSyncingTheCommit`, `AFailedSyncLeavesAWayOut` (theory: sync now, push off, new repository), `ADeadDeliveryDoesNotLockTheTask`,
`TheDefaultBranchIsRefusedAtHandoverAndRetry`, `WithPushOffHandoverAndRetryAreUnchanged`, `OneActivityEntryPerFinalState`, `TheBoardQueryCountDoesNotGrowWithCards` (live PostgreSQL),
`NoTokenInLogsRowsMessagesOrResponses` (canary: one full success and one full failure through the service).
