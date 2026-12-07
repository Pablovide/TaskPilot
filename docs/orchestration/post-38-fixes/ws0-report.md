# WS0 report - Foundation

## Summary

Domain rules, error codes, activity types, persistence mappings, DTOs, API contract, docs and ADRs 0135-0138 for the post-3.8 batch.
69 operations; `RemoveAttachment` and `RetryAgentRun` answer 501. No service logic, handler or screen.

## Files

- `src/TaskPilot.Domain.Contracts/{Tasks,Agents,Common/Storage}/**`
- `src/TaskPilot.Infrastructure.Impl`: Persistence/Configurations (TaskItem, AgentRun, RefinementRound), Queries (TaskReadStore,
  BoardReadStore), Attachments/LocalFileAttachmentStorage (stub `ListKeysAsync`), Seeding/DemoDataSeeder (new `Create` arguments)
- `src/TaskPilot.Api`: Contracts (BlockInfo, ReassignmentDto, MoveTaskRequest, TaskErrorFields, mappings, AgentRunResponse,
  QueueAnalystRunRequest, RetryAgentRunRequest), AgentRunsController, AttachmentsController
- Minimal caller fixes: TaskCommands (enum case), AgentHandoverService, TaskMemoryProvider, AnalystEffects, Worker analyst binding
- Tests in `TaskPilot.Domain.Tests` and `TaskPilot.Api.Tests`; `docs/api/**`, `docs/domain/*`, `docs/db/schema.md`,
  `docs/architecture/state-machines/{task-status,refinement-round}.md`, `docs/adr/**`

## Decisions implemented (F/C ids)

F2/C5 (domain, port, contract), F3/C2/C3 (domain, contract), F4/C8/C9/C10 (domain, contract), F7/C6, C7, C11 (reason text), C12/C16
(options), C15 (reason, `failureDetail`), C18, C19, C20.

## Reproduction and root cause

Not applicable (WS1, WS2).

## Tests added (each one named)

- `TaskItemPost38Tests`: ReturnToToDoFromDoingReviewDoneMovesToToDoKeepsScoreAssigneeBlock, ReturnToToDoFromDoneClearsResolvedAt,
  ReturnToToDoFromBacklogOrToDoIsInvalidTransition, ReturnToToDoWhileBlockedIsAllowed, ReturnToBacklogFromDoneReopensAndClearsResolvedAt,
  ReturnToBacklogWhileBlockedIsAllowed, PromoteManuallyWithoutScoreWhenTaskHasScoreKeepsScore,
  PromoteManuallyWithoutScoreWhenTaskHasNoScoreFailsScoreRequired, PromoteManuallyWithScoreReplacesScore, CompleteStillOnlyFromReview,
  AssignOnDoneStillTaskClosed, RemoveAttachmentExistingRemovesAndRaisesAttachmentRemoved, RemoveAttachmentUnknownFailsAttachmentNotFound,
  RemoveAttachmentOnDoneTaskIsAllowed, FlagBlockedByAgentSetsSetByAgent, FlagBlockedByHumanSetByAgentFalse,
  TaskErrorsAgentNotAssignedIsConflict, TaskErrorsContextNoteRequiredRemoved,
  ActivityTypeAppendedValuesAttachmentRemoved19AgentRunRetried20
- `TaskTransitionsTests.ForDragCoversEveryPairOfTheC2Table`
- `TaskItemReassignTests`: ReassignWithoutContextNoteSucceedsStoresNullNote, ReassignWithContextNoteStoresTrimmedNote,
  ReassignHumanToAgentWithoutInstructionStillFailsInstructionRequired, ReassignWithoutBranchStillFailsWorkingBranchRequired
- `ManualRetryDomainTests`: QueueRetryTriggerPipelineWithoutRetryOfFails, QueueNormalTriggerWithRetryOfFails,
  QueueRetryTriggerAnalystWithoutRetryOfSucceeds, QueueRetryTriggerRaisesAgentRunQueuedWithTriggerAndRetryOf,
  RecordFailureDetailCapsTheTextAndNeedsAStartedRun, SupersedeOpenRoundSetsNeedsAnotherRoundAndSupersededAt, SupersedeNotOpenFailsNotOpen,
  CreateNormalRoundChainAtMaxRoundsFailsMaxRoundsReached, CreateRetryRoundChainAtMaxRoundsSucceedsStartedByRetry,
  CreateAnyRoundTotalAtMaxManualRoundsFailsMaxRoundsReached, AnalystOptionsMaxManualRoundsBelowMaxRoundsInvalid,
  PipelineOptionsWholeFileMaxBytesAndImplementerTimeoutValidated, AgentErrorsRunNotRetryableIsConflict
- `TaskCommandsTests.DoneReopenThroughMoveIsNotWiredYet` (transitional, see requests)

### Existing assertions changed

| Test | Change | Reason |
|---|---|---|
| TaskTransitionsTests table; DoneIsTerminalAndSameColumn... -> SameColumnIsNotATransition | new pairs | C2 |
| TaskItemTransitionTests: ReturnToBacklogFromBacklogOrDoneFails -> ...FromBacklogFails; DoneIsTerminalForEveryMove -> DoneRefusesEveryForwardMoveAndEscalation | Done can return | F3 |
| TaskCommandsTests.DoneIsTerminal -> DoneCannotMoveForwardOrBackIntoDoing (Doing, Review only) | ToDo/Backlog are now allowed pairs | F3 |
| TaskCommandsTests.ReassignNeedsAContextNote -> ReassignDoesNotNeedAContextNote; reassign tests expecting the note error now expect success | note optional | F7 |
| AgentHandoverServiceTests: two `ContextNoteRequired` assertions removed | code removed | C6 |
| AgentRunReasonsTests, AgentRunExecutorTests: reason text and count | C11, C15 | |
| ActivityTypeTests count 19 -> 21 | C19 | |
| AuthorizationParityTests 67 -> 69, ProjectAccess 42 -> 44, two pending entries | C20 | |
| Every `RefinementRound.Create` call | new signature, same behaviour | C9 |

## ADRs written or superseded

0135, 0136, 0137, 0138. Headers: 0016 superseded by 0135; 0040 (note rule superseded by 0137); 0069 (amended by 0135).

Index rows for `docs/adr/README.md`:

- 0135 Tasks move back to ToDo or Backlog from any status; Done can be reopened (Accepted)
- 0136 Attachment removal and stored-file lifecycle (Accepted)
- 0137 Assignment without a context note (Accepted)
- 0138 Manual agent retries: run trigger, round caps, supersede and block author (Accepted)
- 0016 -> Superseded by 0135

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean |
| `dotnet test TaskPilot.slnx -c Release` | Domain 2263 passed; Api 794 passed, 14 skipped (live) |
| `redocly lint docs/api/openapi.yaml` | valid, 0 errors, 0 warnings; bundle and JSON fixture regenerated |
| temporary `dotnet ef migrations add` | columns as listed below; probe removed |
| `web` lint / typecheck / build | NOT RUN: no web file changed, `web/node_modules` absent |
| runtime OpenAPI vs contract | NOT RUN beyond operation/authorization parity (69/69) |

## DECISION items

- `BlockedByAgent` is `bit NULL`, not `not null default 0` (C7): EF maps the block as an optional complex type. Rejected: a non-null
  column, which the model cannot express.
- `AgentRun.FailureDetail` + `RecordFailureDetail` + column added here: WS2 must store it and may not add columns.
- Inconsistent trigger/retryOf answers `Agents.RunNotRetryable` (no new code outside C18).
- `RefinementRound.Create(taskId, chainRounds, maxRounds, totalRounds, maxManualRounds, startedByRetry, proposed, questions,
  rationale, producedBy, now)`.
- `MaxManualRounds` upper bound 50.
- `ListKeysAsync` returns `StoredAttachmentKey(Key, StoredAt)` for the 10-minute rule.
- `PromoteManually` without a new score raises `TaskStatusChanged` with the kept score.
- Contract `mode` values are lowercase `normal|retry` as C9 writes them (binding is case-insensitive), unlike the PascalCase enum
  convention.

## Requests for changes outside owned files

- **Lead (migration, db/init):** `TaskItems.BlockedByAgent bit NULL` **plus** `UPDATE [tasks].[TaskItems] SET [BlockedByAgent] = 0
  WHERE [BlockedText] IS NOT NULL` (without it, loading an already blocked task fails); `Reassignments.ContextNote` NULL;
  `AgentRuns.Trigger int default 0` (+ CK), `RetryOf`, `FailureDetail nvarchar(500)`; `RefinementRounds.SupersededAt`,
  `StartedByRetry`; `CK_ActivityEntries_Type` up to 20.
- **WS3:** `TaskCommands.Move` applies `task.Move(position)` before the column command, which Done refuses: reopening answers
  `Tasks.TaskClosed` until the position is applied after the command for a Done source. Also make `score` optional there (it still
  raises `ScoreRequired` for a scored task), add the C4 check, replace `DoneReopenThroughMoveIsNotWiredYet`. Remove the
  `FirstAssignmentNote` placeholder, print the memory `Context note:` line only when present, implement `ListKeysAsync` (throws
  `NotSupportedException` now), implement `RemoveAttachment` and move it from `PendingProjectAccess` to coverage.
- **WS1:** bind `QueueAnalystRunRequest` in `QueueAnalystRun` (add the 400 response attribute); pass real chain/total/retry values in
  `AnalystEffects` (today: total as chain, no retry); `docs/architecture/agents/analyst.md` still quotes "Task is no longer in
  Backlog." and the handler still ends that case `Failed`.
- **WS2:** implement `RetryAgentRun` (make it async, move it to coverage); `AgentRunRetried` mapping (queued and hand-over handlers
  must skip `Trigger = Retry`); `agent-run.md`.
- **WS4:** `blocked.setByAgent`, `trigger`, `retryOf`, `failureDetail`, nullable `contextNote`, activity types 19-20.
- **Lead/docs:** `running-locally.md`: `Agents__Analyst__MaxManualRounds`, `Agents__Pipeline__WholeFileMaxBytes`,
  `Agents__Pipeline__ImplementerTimeoutSeconds`.
