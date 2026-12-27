# WS0 report - Domain rule, after-commit collector, contract docs

## Summary

- Every transition into Backlog or ToDo removes the assignee and raises `TaskUnassigned` once. The missing-context escalation is the one
  exception.
- In-process handlers of any module can queue an integration message with `IPostCommitMessages`. A decorator of the unit of work
  publishes it after the commit. `EfUnitOfWork` is unchanged.
- Docs, API descriptions and ADRs 0158 and 0159 are written; the bundle and the fixture are regenerated.

## For WS1

- Inject `IPostCommitMessages` and call `Add(new SyncRepository(project.Id, link.Id, domainEvent.OccurredAt))`. Do not save or publish.
- For tests with the real decorator, `PostCommitUnitOfWork(inner, messages)` and `PostCommitMessages(syncDispatcher, runDispatcher,
  logger)` are internal and visible to `TaskPilot.Api.Tests`. `TaskPilot.Domain.Tests` needs a small fake of the port.
- The HTTP harnesses that call `AddDomain` without `AddInfrastructure` do not register `IPostCommitMessages`. If one of them resolves your
  handler, register a fake there.
- A failed save drops the messages, and so does `DiscardChanges`. The retry of C3 raises the event again on the reloaded task, so
  the handler adds the message again.

## Files

- Domain.Contracts: `TaskItem.cs`, `TaskUnassigned.cs`, `UnassignReason.cs`, `Common/Messaging/IPostCommitMessages.cs`.
- Infrastructure.Impl: `Messaging/PostCommitMessages.cs`, `Persistence/PostCommitUnitOfWork.cs`, the registration lines.
- Tests: `TaskItemUnassignTests.cs`, `PostCommitUnitOfWorkTests.cs` (new); three files adapted (below).
- Docs: task-status.md, git.md, messaging.md, activity.md, domain-model.md, rule-coverage.md, `docs/api` (tasks.yaml, board-move.md,
  reassignment.md, bundle), JSON fixture, ADRs.

## Decisions covered

S1 (collector only), S2, S3, C2 (no activity type added), C4, C7, C8, C9. The demo seeder needs no change: it promotes before it assigns.
S5 is not part of WS0, so there is no root cause to report.

## Tests added

Domain.Tests, `TaskItemUnassignTests`: EveryTransitionIntoBacklogOrToDoClearsTheAssignee,
UnassigningRaisesTaskUnassignedOnceAfterTheStatusChange, UnassignedTaskMovedBackRaisesNoTaskUnassigned,
BlockedTaskMovedBackIsUnassignedAndStaysBlocked, MovingBackKeepsWorkingBranchScoreAndHandoverHistory,
EscalateForMissingContextKeepsTheAssignee, ForwardMovesAndReturnToDoingKeepTheAssignee, CompleteKeepsTheAssignee,
StartDoingAfterReturnToToDoNeedsAnAssignee, FailedMoveKeepsTheAssignee.

Api.Tests, `PostCommitUnitOfWorkTests`: MessageIsPublishedOnlyAfterTheCommit, MessageAddedByAHandlerDuringTheSaveIsPublished,
FailedSaveDiscardsMessages, ThrowingSaveDiscardsMessagesAndRethrows, DiscardChangesDiscardsMessages, MessageIsPublishedOnceAcrossTwoSaves,
FailedPublishDoesNotFailTheSave, HangingPublishIsAbandonedAfterTheLimit, PublishIgnoresTheRequestToken,
BothUnitOfWorkPortsResolveToTheSameDecorator. One more than the brief: AMoveBackIsTrackedAsAnUpdateThatClearsTheAssignee, because this is
the first write that sets a stored assignee back to null.

## Existing tests changed

| Test | Change | Reason |
|---|---|---|
| `TaskItemPost38Tests.ReturnToToDoFromDoingReviewDoneMovesToToDoKeepsScoreAssigneeBlock` | Renamed `...KeepsScoreAndBlock`; expects the unassign event | It asserted that the assignee is kept |
| `TaskItemTransitionTests.ReturnToBacklogFromAnyOpenStatus` | Looks for the one `TaskStatusChanged` among the events | A second event is raised now |
| `RetryAgentRunServiceTests.RetryPreCheckOrderFollowsC10` | Reaches Backlog by the escalation instead of `ReturnToBacklog` | A human move removes the agent, which an earlier check refuses |

## ADRs

New: 0158, 0159. Amended (header, and text where it was wrong): 0135, 0127, 0017 by 0158; 0029, 0086, 0106 by 0159.

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test` TaskPilot.Domain.Tests, Release | 2425 passed, 0 failed (2402 before) |
| `dotnet test` TaskPilot.Api.Tests, Release | 919 passed, 0 failed, 30 skipped (897 and 30 before; the skipped ones are the opt-in live tests) |
| `redocly lint docs/api/openapi.yaml` | valid, 0 errors, 0 warnings |
| `redocly bundle` (YAML and JSON fixture) | regenerated, 69 operations in both |

The two test projects ran separately, in parallel, instead of through the solution; they are the only test projects.
NOT RUN: the opt-in live PostgreSQL tests, and a publish through a real RabbitMQ. The collector is tested with fakes.

## DECISION items

1. `IPostCommitMessages` has one typed `Add` per message contract. Rejected: `Add(object)` (an unknown type fails only at run time) and
   delegates (a handler test could not see the message).
2. The publish Warning has the message type and the exception type only. The text of a broker exception can name the host or user.
3. The 2 second limit is a constant, not a setting; the contract fixes it.
4. The enum is named `UnassignReason`; the contract gave only its values.
5. A second message is not tried once the shared limit is used up; it is logged like a failed one.
6. ADRs 0017, 0029, 0086 and 0106 got a header note although the brief names only 0135 and the hand-back ADR, because each stated
   something that is no longer true.
7. Corrected in passing, in owned docs: `Assign` was described as raising no event, and `reassignment.md` said that a first assignment to
   the agent answers 200.

## Side effect to know

`RetryAgentRun` answers 409 `Tasks.AgentNotAssigned` after a human moved the agent's task back to ToDo or Backlog. Before, ToDo allowed the
retry. It follows from the rule; a new hand-over continues the work. Recorded in ADR 0158.

## Requests outside owned files

- `docs/adr/README.md` (lead): rows for 0158 and 0159, and the amended marks of 0017, 0029, 0086, 0106, 0127 and 0135.
- WS2: check that the web does not offer "retry" on a task the agent no longer has.
- Migration (blocked, C2): activity types `Unassigned` and `RepositorySyncRequested`.
