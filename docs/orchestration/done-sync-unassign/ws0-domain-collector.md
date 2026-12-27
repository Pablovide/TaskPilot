# WS0 - Domain rule, after-commit collector, contract docs (agent: Claude Code)

Read `docs/orchestration/done-sync-unassign/shared-rules.md` and `contract.md` first; both are part of this brief. ADRs: 0158, 0159.

## You OWN

- `src/TaskPilot.Domain.Contracts/Tasks/TaskItems/TaskItem.cs`, the new event `TaskUnassigned` and its reason enum
  (`MovedToBacklog`, `MovedToToDo`) beside the other task events, `src/TaskPilot.Domain.Tests/Tasks/**`.
- `IPostCommitMessages` (port in `Domain.Contracts/Common/Messaging`), its scoped implementation and `PostCommitUnitOfWork :
  IOptimisticUnitOfWork` in `Infrastructure.Impl`, and the registration lines in `InfrastructureServiceCollectionExtensions.cs`:
  both `IUnitOfWork` and `IOptimisticUnitOfWork` resolve to the same scoped decorator around `EfUnitOfWork`. Their tests in
  `TaskPilot.Api.Tests/Infrastructure`.
- Docs: `docs/architecture/state-machines/task-status.md`, `git.md`, `messaging.md`, `docs/domain/activity.md` (only a short note that
  the two types wait for a migration, C2), `domain-model.md`, `rule-coverage.md`, `docs/api/**`, ADRs 0158 and 0159, amendments to
  0135 and to the ADR that describes the hand-back (find it: 0127 / 0128 and the 3.7/3.8 ADRs), your report.
- Other Domain.Tests / Api.Tests assertions that break because a move now unassigns.

## Work

1. **Rule (S2, C7, C8).** Private `ClearAssignee` called from the transition path; every transition into Backlog or ToDo clears and
   raises `TaskUnassigned(TaskItemId, From, By, Reason, OccurredAt)` once; no event when there was no assignee; the escalation is the
   explicit exception. Working branch, score, block and hand-over history are kept. Update the now wrong comments and XML docs.
   Check the demo seeder needs no change (it promotes before it assigns); if it does, request it.
2. **Collector (S1, C4).** Generic: a handler of any module can add a message; the design must let WS1's handler (in Domain.Impl)
   add a `SyncRepository`. Every save method of the decorator, plus `DiscardChanges`, follows C4. A save that dispatches handlers which
   add messages works, and one save never publishes twice.
3. **ADR 0158** "A move into Backlog or ToDo unassigns the task" (amends 0135; states the escalation exception and that the activity
   entry is pending, C2). **ADR 0159** "Messages of in-process handlers are published after the commit by a unit-of-work decorator"
   (closes the open point in messaging.md; states C4 and C9).
4. **Docs (S3).** task-status.md: side-effect column, escalation row, other rules, the `TaskUnassigned` event, a choreography row for
   `QueueRepositorySyncOnTaskDone` (WS1 builds it now). git.md: Done trigger and coalescing. messaging.md: the collector, and the
   "never inside SaveChanges" text and diagram. No doc may still say that a backward move keeps the assignee. In `docs/api` the
   descriptions of Move, Promote and the board-move and reassignment flows; response shapes and enums unchanged (C2).

## Tests (named)

Domain.Tests: `EveryTransitionIntoBacklogOrToDoClearsTheAssignee` (theory over ReturnToBacklog from ToDo/Doing/Review/Done,
ReturnToToDo from Doing/Review/Done, PromoteManually, PromoteToToDo), `UnassigningRaisesTaskUnassignedOnceAfterTheStatusChange`,
`UnassignedTaskMovedBackRaisesNoTaskUnassigned`, `BlockedTaskMovedBackIsUnassignedAndStaysBlocked`,
`MovingBackKeepsWorkingBranchScoreAndHandoverHistory`, `EscalateForMissingContextKeepsTheAssignee`,
`ForwardMovesAndReturnToDoingKeepTheAssignee`, `CompleteKeepsTheAssignee`, `StartDoingAfterReturnToToDoNeedsAnAssignee`,
`FailedMoveKeepsTheAssignee`.
Api.Tests: `MessageIsPublishedOnlyAfterTheCommit`, `MessageAddedByAHandlerDuringTheSaveIsPublished`, `FailedSaveDiscardsMessages`,
`ThrowingSaveDiscardsMessagesAndRethrows`, `DiscardChangesDiscardsMessages`, `MessageIsPublishedOnceAcrossTwoSaves`,
`FailedPublishDoesNotFailTheSave`, `HangingPublishIsAbandonedAfterTheLimit`, `PublishIgnoresTheRequestToken`,
`BothUnitOfWorkPortsResolveToTheSameDecorator`.

## Extra commands

From the repository root: the redocly lint and bundle commands of `docs/api` (see its README / earlier reports; lint 0 errors
0 warnings), regenerate the JSON fixture the parity tests read; operations stay 69.
