# WS1 report - Repository sync on Done

## Summary

The accepted Done handler, retry behavior, and ADR 0160 remain unchanged. I repaired the returned test set, restored the existing named tests, and moved end-to-end move and post-commit assertions into `DoneMovePipelineTests`, where the real `TaskCommands`, `QueueRepositorySyncOnTaskDone`, `PostCommitUnitOfWork`, and `PostCommitMessages` run with in-memory repositories and a fake broker.

## Tests added

- `DoneMovePipelineTests.HandlerNeitherSavesNorPublishes`: verifies the handler has no unit-of-work or broker dispatcher constructor dependency, makes no save, and leaves the fake broker empty.
- `MessageIsPublishedOnlyAfterTheMoveCommits`: performs a Review -> Done command and checks commit-before-publish ordering.
- `RolledBackMovePublishesNothing`: exhausts three failed conditional saves and checks there is no publication.
- `BrokerFailureDoesNotFailTheDoneMove`: verifies a broker exception does not change the successful command result.
- `TwoDoneMovesPublishOneSync`: moves two Review tasks for one project and verifies coalescing leaves one message.
- `DoneMoveSurvivesAConcurrentLinkWrite`: a concurrent writer queues the project link during the first save; retry succeeds and the handler coalesces the second attempt.
- `MoveGivesUpAfterThreeConflicts`: uses a Review -> Done move, verifies three failed saves produce 412, and checks no message is published.
- `DoneMoveSurvivesAConcurrentLinkWriteOnPostgres`: opt-in `PostgresFact` using a second DbContext to queue the link between the command load and save; it checks Done, a queued link, and at most one message. **NOT RUN** because `TASKPILOT_PG_TEST` is not configured in this worktree; the lead can run it with the stack credentials.
- Added separate unassignment assertions for `AnalystPromotionUnassignsTheTask`, `MissingContextEscalationRaisesNoTaskUnassigned`, and `HandoverToTheAgentFromAnUnassignedToDoTaskUsesTheFirstAssignmentPath` while restoring their prior named tests.

## Tests changed or restored

- Restored `TaskCommandsTests.Operations` to include `move`, so the 404, access, archived, and stale-version theory cases cover Move again. Kept `ConcurrentWriteOnSaveIsPreconditionFailed` on its prior non-Move operation set because Move now retries; persistent Move conflicts are covered separately by `MoveGivesUpAfterThreeConflicts`.
- Restored `MoveStatusChangeWithActiveRunReturnsAgentRunActive` with its Backlog -> ToDo case; retained the separate assigned-task case as `MoveWithAnActiveRunIsRefusedAndKeepsTheAssignee`.
- Restored `PromoteWithAReadyRoundMovesToToDoWithItsScore`; retained the new human unassignment assertions in `HumanPromotionOfAReadyRoundUnassignsTheTask`.
- Restored `FirstRunReadyCreatesEvaluatedRoundAndPromotes`, `HandBackOnMissingContextBacklogAndReassignedToDelegatorWithQuestionInNote`, `EscalateForMissingContextKeepsTheAssignee`, and `HandoverFirstAssignmentToAgentWritesNoPlaceholderNote`; added their distinct unassignment or handover checks under separate names.
- Removed the old shallow handler-only versions of the six move/post-commit integration cases from the Domain test project so the required names now refer to the real combined pipeline tests.
- Grepped every test name cited in `docs/domain/rule-coverage.md`; corrected three stale citations to match the existing `DomainImplReferencesOnlyContractsAndDependencyInjectionAbstractions`, `AssignSetsAssigneeWithoutReassignmentAndRaisesTaskAssigned`, and `EditDetailsTrimsAndStoresTitleAndDescriptionAndRaisesOneEvent` test names.

## Decisions

- **DECISION D6:** a save conflict during Move retries the complete guarded operation up to three times with the original If-Match. A stale task version or persistent conflict returns 412; the append-only 409 response does not apply to a conditional Move.
- **DECISION D7:** the Projects.Repositories Done handler uses the Tasks read repository because `TaskStatusChanged` contains a task id but no project id, and it must resolve the project before queuing the sync.
- C2 stays blocked: no activity types, schema changes, or activity writes were introduced.

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | Passed, 0 warnings, 0 errors. |
| `dotnet format TaskPilot.slnx --verify-no-changes` | Passed, exit 0. |
| `dotnet test TaskPilot.slnx -c Release` | Passed: Domain 2448; Api 926 passed, 31 skipped, 0 failed. |
| Focused `DoneMovePipelineTests` | Passed: 7/7 |
| `DoneMoveSurvivesAConcurrentLinkWriteOnPostgres` | NOT RUN: no `TASKPILOT_PG_TEST` connection string |

## Files and requests outside owned files

The lead-only `docs/orchestration/done-sync-unassign/status.md` edit was removed. Please add ADR 0160 to `docs/adr/README.md` during lead integration; no other outside-file request remains.
