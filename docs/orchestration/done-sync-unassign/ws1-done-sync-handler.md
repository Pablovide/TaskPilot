# WS1 - Repository sync on Done (agent: Codex, or Claude Code if Codex cannot run)

Read `docs/orchestration/done-sync-unassign/shared-rules.md` and `contract.md` first; both are part of this brief. Then read
`ws0-report.md`, ADR 0158 and 0159, `docs/architecture/git.md` and `messaging.md`. ADR: 0160. WS0 is already in your base.

## You OWN

- `QueueRepositorySyncOnTaskDone` in `src/TaskPilot.Domain.Impl/Projects/Repositories/` (handlers are registered by assembly scan).
- `src/TaskPilot.Domain.Impl/Tasks/Commands/TaskCommands.cs`: only the retry of C3 in `MoveAsync`.
- `HandBackTaskOnMissingContext.cs`, `AnalystEffects.cs`: only if a test shows they need a change.
- Their tests in `TaskPilot.Domain.Tests` and `TaskPilot.Api.Tests`; ADR 0160; `ws1-report.md`.

Do NOT add activity types or activity handlers: they are BLOCKED (C2).

## Work

1. **Handler (S1, C5, C6).** `IDomainEventHandler<TaskStatusChanged>`, acts only on `To == Done`. Loads the task's project. No
   project, archived, or no link: success, nothing done. Link Queued or Syncing and not stale: coalesced, nothing written and nothing
   published (the project must not become modified). Otherwise `Project.MarkSyncQueued`, `IProjectRepository.UpdateAsync`, and a
   `SyncRepository` added to the WS0 collector. It never saves, never publishes itself, and returns success for every business outcome.
   No access check and no HTTP rate limit.
2. **Retry (C3)** in `MoveAsync`, reusing the constant and style of `TaskWriteGuard.RunAppendOnlyAsync` where it fits. A stale If-Match
   must still answer 412 (not 409), and a persistent conflict answers 412 after the last attempt.
3. **ADR 0160** "Every move to Done queues a repository sync" (trigger, coalescing as the only throttle, C3, C5, lost publish, options
   rejected: a separate unit of work after the commit; the HTTP rate limit).

## Tests (named; a report that misses one is sent back)

`DoneQueuesASyncForALinkedProject`, `DoneWithoutALinkDoesNothing`, `DoneInAnArchivedProjectDoesNothing`,
`LinkWithoutCredentialIsQueued`, `PendingSyncIsCoalesced` (theory Queued, Syncing), `StalePendingSyncIsQueuedAgain` (theory Queued,
Syncing), `FinishedSyncIsQueuedAgain` (theory NeverSynced, Succeeded, Failed), `OtherTransitionsQueueNothing` (theory, incl. Done ->
ToDo and Done -> Backlog), `HandlerNeitherSavesNorPublishes`, `MessageIsPublishedOnlyAfterTheMoveCommits`,
`RolledBackMovePublishesNothing`, `TwoDoneMovesPublishOneSync`, `DoneMoveSurvivesAConcurrentLinkWrite`,
`DoneMoveWithAStaleTaskVersionIsStillRefused`, `MoveGivesUpAfterThreeConflicts`, `BrokerFailureDoesNotFailTheDoneMove`,
`AnalystPromotionUnassignsTheTask`, `HumanPromotionOfAReadyRoundUnassignsTheTask`,
`MissingContextEscalationHandsTheTaskBackToTheDelegator`, `MissingContextEscalationRaisesNoTaskUnassigned`,
`HandoverToTheAgentFromAnUnassignedToDoTaskUsesTheFirstAssignmentPath`, `MoveWithAnActiveRunIsRefusedAndKeepsTheAssignee`.
