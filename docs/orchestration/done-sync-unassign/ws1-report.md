# WS1 report - Repository sync on Done

## Summary

- Added `QueueRepositorySyncOnTaskDone`: entering Done queues the linked project's repository sync in the same unit of work. Pending
  non-stale syncs coalesce; missing task/project/link and archived projects are successful no-ops.
- Added a three-attempt guarded retry for Move saves that lose on optimistic concurrency. Each retry uses the original If-Match
  version; stale task versions and persistent save conflicts return 412.
- Activity types `RepositorySyncRequested` and `Unassigned` remain blocked by C2. No handler activity writes or schema changes were
  added. WS2 owns the shell work and S5 reproduction.

## Files

- `src/TaskPilot.Domain.Impl/Projects/Repositories/QueueRepositorySyncOnTaskDone.cs`
- `src/TaskPilot.Domain.Impl/Tasks/Commands/TaskCommands.cs`
- `src/TaskPilot.Domain.Tests/Projects/Repositories/QueueRepositorySyncOnTaskDoneTests.cs`
- `src/TaskPilot.Domain.Tests/Tasks/Commands/TaskCommandsTests.cs`
- `src/TaskPilot.Domain.Tests/Tasks/Commands/Fakes/FakeServices.cs`
- `src/TaskPilot.Domain.Tests/Tasks/TaskItems/TaskItemUnassignTests.cs`
- `src/TaskPilot.Domain.Tests/Agents/Analyst/AnalystEffectsTests.cs`
- `src/TaskPilot.Domain.Tests/Agents/Choreography/ChoreographyTests.cs`
- `src/TaskPilot.Domain.Tests/Agents/Handover/AgentHandoverServiceTests.cs`
- `src/TaskPilot.Domain.Tests/Common/Conventions/DependencyConventionTests.cs`
- `src/TaskPilot.Api.Tests/Infrastructure/ActivityHandlersDispatchTests.cs`
- `src/TaskPilot.Api.Tests/Infrastructure/PostCommitUnitOfWorkTests.cs`
- `docs/adr/0160-every-move-to-done-queues-a-repository-sync.md`
- `docs/orchestration/done-sync-unassign/status.md`
- `docs/orchestration/done-sync-unassign/ws1-report.md`

## Decisions (S and C ids)

- S1/C5/C6: use event time and `RepositorySyncTiming.StaleAfter`; credential absence does not stop a public-repository sync.
- C2: do not add activity types or schema changes.
- C3: retry the complete Move with the same expected task version up to three save attempts; persistent conflicts answer 412.
- C4/C9: use the existing collector after commit; the existing manual sync and agent publish call sites stay unchanged.
- D6: Move conflicts stay 412 after the last attempt. Rejected the append-only 409 because Move is conditional.
- D7: the Projects.Repositories handler may read Tasks because the event has a task ID but no project ID; this is recorded in the module
  dependency convention.

## Root cause (S5)

S5 was not reproduced in WS1. WS2 owns shell reproduction and repair; see the WS2 report for its result.

## Tests added or renamed

The 22 required test names are present:

`DoneQueuesASyncForALinkedProject`, `DoneWithoutALinkDoesNothing`, `DoneInAnArchivedProjectDoesNothing`,
`LinkWithoutCredentialIsQueued`, `PendingSyncIsCoalesced` (Queued, Syncing), `StalePendingSyncIsQueuedAgain` (Queued, Syncing),
`FinishedSyncIsQueuedAgain` (NeverSynced, Succeeded, Failed), `OtherTransitionsQueueNothing` (including Done -> ToDo and Done -> Backlog),
`HandlerNeitherSavesNorPublishes`, `MessageIsPublishedOnlyAfterTheMoveCommits`, `RolledBackMovePublishesNothing`,
`TwoDoneMovesPublishOneSync`, `DoneMoveSurvivesAConcurrentLinkWrite`, `DoneMoveWithAStaleTaskVersionIsStillRefused`,
`MoveGivesUpAfterThreeConflicts`, `BrokerFailureDoesNotFailTheDoneMove`, `AnalystPromotionUnassignsTheTask`,
`HumanPromotionOfAReadyRoundUnassignsTheTask`, `MissingContextEscalationHandsTheTaskBackToTheDelegator`,
`MissingContextEscalationRaisesNoTaskUnassigned`,
`HandoverToTheAgentFromAnUnassignedToDoTaskUsesTheFirstAssignmentPath`,
`MoveWithAnActiveRunIsRefusedAndKeepsTheAssignee`.

## ADRs

- Added ADR 0160, Accepted: every move to Done queues one repository sync subject to coalescing, with the C3 retry and after-commit
  publish behavior.

## Verification

| Command | Result |
|---|---|
| `dotnet restore TaskPilot.slnx` | Passed; restored the worktree's missing NuGet assets. |
| `dotnet build TaskPilot.slnx -c Release` | Passed, 0 warnings, 0 errors. |
| `dotnet format TaskPilot.slnx --verify-no-changes` | Passed, exit 0. |
| `dotnet test TaskPilot.slnx -c Release` | Passed: Domain 2439/2439; Api 924 passed, 30 skipped, 0 failed. |

Focused runs passed: Domain tests covering task commands, sync handler, unassignment, analyst promotion, hand-back and hand-over: 204;
Api collector tests: 27.

## DECISION items

- D6: retry a Move after a save conflict with the original If-Match; persistent conflicts remain 412.
- D7: allow the handler's narrow Projects-to-Tasks read dependency because `TaskStatusChanged` contains no ProjectId.

## Requests outside owned files

- Lead: add ADR 0160 to `docs/adr/README.md`.
- C2 migration for the two activity types remains blocked and requires a separately authorized schema change; no WS1 file requests
  that change.
