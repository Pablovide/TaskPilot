# WS1 report - Task memory, hand-over and choreography

Branch `Pablovide/feat-agent-pipeline-ws1`, committed locally, never pushed.

## Summary

Built the hand-over service behind `IAgentAssignment` (P3, C12, C13): pre-checks in contract order, one unit of work, run published
after commit, the index race mapped to `Agents.RunAlreadyActive`, first assignment = `Assign(caller)` + `Reassign(Agent)`, agent ->
human refused with `Tasks.AgentRunActive` while a run is active. `TaskCommands.AssignAsync` delegates and `AssignTask` answers 202
with the run and its `Location`, or 200 with the task; the 501 branch is gone. Built task memory (P4, C15, C17): the pure
`TaskSummaryComposer`, the idempotent run-summary writer, `TaskMemoryProvider` (order, budget share, drop rules, untrusted), and the
analyst hook (no history -> prompt and 3.6 golden unchanged). Built choreography rows 1, 2, 4, 5 and 6 (P5, C16) with the
`followUp` on `AgentRunFinished`, and the C14 activity handlers (`AgentHandover`, `AgentStageCompleted`, `SummaryAdded`, the
Pipeline fields of `AgentRunFinished`). All required .NET commands are green. The web commands are NOT RUN: no web file changed and
the worktree has no `node_modules`.

## Files

- New `src/TaskPilot.Domain.Impl/Agents/Handover/`: `AgentHandoverService.cs`, `AgentHandoverServiceCollectionExtensions.cs`.
- New `src/TaskPilot.Domain.Impl/Agents/Memory/`: `ITaskMemoryProvider.cs`, `TaskMemoryProvider.cs`, `TaskSummaryComposer.cs`,
  `ComposedSummary.cs`, `StageOutputReader.cs`, `TaskMemoryServiceCollectionExtensions.cs`.
- New `src/TaskPilot.Domain.Impl/Agents/Choreography/`: `StartTaskOnRunStarted.cs`, `SendTaskToReviewOnRunSucceeded.cs`,
  `HandBackTaskOnMissingContext.cs`, `FlagTaskBlockedOnRunEscalated.cs`, `CancelRunOnTaskBlocked.cs`,
  `AddRunSummaryOnPipelineRunFinished.cs`, `PipelineFollowUps.cs`, `PipelineRunEvents.cs`, `ChoreographyEvents.cs`,
  `ChoreographyServiceCollectionExtensions.cs`.
- `src/TaskPilot.Domain.Impl/Tasks/Activity/`: new `AgentHandoverActivityHandler.cs`, `AgentStageCompletedActivityHandler.cs`,
  `SummaryAddedActivityHandler.cs`; changed `ActivityData.cs`, `AgentRunActivityData.cs`, `AgentRunFinishedActivityHandler.cs`,
  `TaskReassignedActivityHandler.cs`.
- `src/TaskPilot.Domain.Impl/Tasks/Commands/TaskCommands.cs`, `TaskCommandErrors.cs` (removed `AgentHandOverNotImplemented`).
- `src/TaskPilot.Domain.Impl/Agents/Analyst/AnalystRunHandler.cs` (memory hook only).
- `src/TaskPilot.Domain.Impl/DomainServiceCollectionExtensions.cs` (own registrations: `AddAgentHandover`, `AddTaskMemory`,
  `AddAgentChoreography`).
- `src/TaskPilot.Api/Controllers/Tasks/TasksController.cs` (AssignTask 202/200), `src/TaskPilot.Api/Contracts/Tasks/TaskErrorFields.cs`
  (`Tasks.InstructionRequired` -> `instruction`).
- Tests: new `Domain.Tests/Agents/Handover/{HandoverFixture,AgentHandoverServiceTests}.cs`,
  `Domain.Tests/Agents/Memory/{PipelineRuns,TaskSummaryComposerTests,TaskMemoryProviderTests}.cs` + `memory.golden.txt`,
  `Domain.Tests/Agents/Choreography/ChoreographyTests.cs`, `Domain.Tests/Tasks/Activity/PipelineActivityHandlerTests.cs`,
  `Domain.Tests/Agents/Analyst/AnalystMemoryTests.cs`, `Api.Tests/Http/{AssignTaskHarness,AssignTaskHttpTests}.cs`; changed
  `TaskCommandsTests.cs`, `ActivityHandlerTests.cs`, `ActivityHandlerScanTests.cs`, `AgentRunActivityHandlerTests.cs`,
  `AnalystHarness.cs`, `Common/Conventions/DependencyConventionTests.cs`.
- Docs: `docs/architecture/state-machines/task-status.md`, `docs/architecture/state-machines/refinement-round.md`,
  `docs/domain/activity.md`, `docs/architecture/ai-layer.md` ("Memory section"), `docs/adr/0127-agent-handover-service.md`,
  `docs/adr/0128-task-memory-summary-writer-composer-provider.md`, this report.

## Decisions implemented (P/C ids)

- P3, C12, C13: hand-over service, pre-check order, one unit of work, publish after commit, race -> `Agents.RunAlreadyActive`,
  first assignment, agent -> human refusal; C20: AssignTask 202 with `Location` + `Retry-After`, 200 with ETag otherwise.
- P4, C15: composer (fixed labels, plain text, <= 4000, outcome table) and the summary writer (idempotent by RunId).
- P4, C17: memory provider (latest hand-over in full, newest 3 summaries in full, older headlines, earlier reassignments as
  one-liners, drop oldest first, share of the call budget, shrink order 3, untrusted); analyst hook.
- P5, C16: choreography rows 1, 2, 4, 5, 6; Pipeline only; idempotent; business failure -> Warning + `followUp`; row 6 only for a
  human block via `RequestCancellation`.
- P9, C14: `AgentHandover` (single entry for human -> agent, excerpt <= 140), `AgentStageCompleted`, `SummaryAdded`,
  `AgentRunFinished` `profile` / `reviewCycles` / `followUp`.
- task-status.md G2, G4, G7 resolved per P3/P5; row 7 documented as the hand-over service, not a handler.

## Tests added

Brief names without underscores (CA1707, WS0 DECISION 1).

- Hand-over (`AgentHandoverServiceTests`): HandoverArchivedProject409First, HandoverNoProvider409ProviderNotConfigured,
  HandoverRepositoryNotSynced409, HandoverTaskInBacklogOrReviewOrDone409AgentHandoverNotAllowed, HandoverBlocked409TasksBlocked,
  HandoverActiveRun409RunAlreadyActive, HandoverPreChecksRunInContractOrder, HandoverMissingInstruction400,
  HandoverQueuesPipelineRunInOneUnitOfWorkThenPublishesAfterCommit, HandoverCopiesProfileAndBudget,
  HandoverIndexRaceMapsToRunAlreadyActive, FirstAssignmentToAgentAssignsCallerThenReassignsDefaultContextNote,
  AgentToHumanWithActiveRun409AgentRunActive, AgentToHumanWithoutActiveRunReassigns, HumanToHumanUnchanged; extra:
  HandoverFromToDoOrDoingIsAllowed, HandoverPreconditionFailedComesBeforeEveryValidationAndConflict,
  HandoverInaccessibleTaskIsNotFound, HandoverStillSucceedsWhenThePublicationFails, HandoverVersionConflictWithoutAnActiveRunStays412,
  FirstAssignmentToAgentRunsTheSamePreChecks, AgentToHumanValidatesTheRequestBeforeTheRunCheck.
- Memory (`TaskMemoryProviderTests`): MemoryNoHistoryReturnsNull, MemoryLatestHandoverAlwaysInFull,
  MemoryNewestThreeSummariesFullOlderAsHeadlines, MemoryEarlierReassignmentsAsOneLiners, MemoryOverBudgetDropsOldestFirst,
  MemorySectionIsUntrustedAndEscapedByBuilder, MemoryGoldenSnapshot (`Domain.Tests/Agents/Memory/memory.golden.txt`); extra:
  MemoryBudgetIsTheConfiguredShareOfTheCallBudget.
- Summary (`TaskSummaryComposerTests`, `ChoreographyTests`): SummarySucceededCompletedWithFilesAndReview,
  SummaryEscalatedWithStagesPartial, SummaryCancelledWithoutStagesFailed, SummaryFailedFailedWithReason,
  SummaryCappedAt4000PlainText, SummaryHandlerWritesOncePerRun, SummaryHandlerIgnoresAnalystRuns; extra:
  SummaryEscalatedMissingContextCarriesTheQuestionAsData, SummaryCancelledWithStagesPartial,
  SummaryOfUnreadableStageOutputStillComposes, SummaryHandlerCoversEveryTerminalState (3 cases),
  SummaryHandlerIgnoresNonTerminalTransitions.
- Choreography (`ChoreographyTests`): StartTaskOnRunStartedToDoToDoing, StartTaskOnRunStartedAlreadyDoingNoOp,
  SendToReviewOnSucceededDoingToReview, SendToReviewOnSucceededBlockedRecordsFollowUpRunStaysSucceeded,
  HandBackOnMissingContextBacklogAndReassignedToDelegatorWithQuestionInNote, FlagBlockedOnEscalatedKeepsAssigneeUsesRunReason,
  FlagBlockedOnEscalatedAlreadyBlockedNoOp, CancelRunOnTaskBlockedHumanBlockRequestsCancellation,
  CancelRunOnTaskBlockedAgentBlockNoOp, ChoreographyAnalystRunsIgnored; extra: StartTaskOnRunStartedBlockedIsLoggedNotRolledBack,
  SendToReviewOnSucceededAlreadyMovedNoOp, HandBackNoteIsCappedAtTheReassignmentNoteLimit, HandBackOnOtherEscalationsIsNotItsRow,
  FlagBlockedOnMissingContextIsNotItsRow.
- Activity (`PipelineActivityHandlerTests`): AgentHandoverHumanToAgentSingleEntryInstructionExcerpt140,
  ReassignHumanToHumanStillReassigned, AgentStageCompletedEntryWithModelAndTokens, SummaryAddedEntry,
  AgentRunFinishedPipelineDataProfileAndLoops; extra: AgentHandoverIgnoresAnalystRuns, AgentRunFinishedAnalystDataHasNoPipelineFields;
  `ActivityHandlerScanTests`: TaskSummaryAddedHasItsActivityHandler.
- Analyst (`AnalystMemoryTests`): AnalystPromptIncludesMemoryWhenTaskHasHistory, AnalystNoMemoryPromptUnchanged (the 3.6 golden
  `AnalystPromptTests.GoldenPromptMatchesExampleFile` still matches unchanged).
- Tasks commands (`TaskCommandsTests`, replacing the two 501 tests): AgentAssigneeIsDelegatedToTheAgentAssignmentPort,
  HandingBackFromTheAgentIsDelegatedToTheAgentAssignmentPort, HumanPathsNeverCallTheAgentAssignmentPort.
- Api.Tests (`AssignTaskHttpTests`): AssignTaskHandOverToAgentReturns202WithRunAndLocation, AssignTaskFirstAssignmentToAgentReturns202,
  AssignTaskHumanToHumanReturns200, AssignTaskAgentRunActiveMaps409, AssignTaskAgentHandoverNotAllowedMaps409; extra:
  AssignTaskInstructionRequiredMaps400OnTheInstructionField, AssignTaskRunAlreadyActiveMaps409.

## ADRs written

- 0127 Agent hand-over service: pre-check order, first assignment, agent -> human refusal (Accepted).
- 0128 Task memory: summary writer, composer and memory provider (Accepted).

## Verification

From `src/`:

- `dotnet build TaskPilot.slnx -c Release` (also `--no-incremental`): succeeded, 0 warnings, 0 errors.
- `dotnet format TaskPilot.slnx --verify-no-changes`: exit 0, no changes.
- `dotnet test TaskPilot.slnx -c Release`: Domain.Tests 2156 passed, 0 failed; Api.Tests 767 passed, 0 failed, 14 skipped (live
  tests, env var not set).
- `npm run lint`, `npm run typecheck`, `npm run build`, raw-colour grep: NOT RUN (no web file changed; no `node_modules`).

## DECISION items

1. `AgentHandoverActivityHandler` listens to the Pipeline `AgentRunQueued`, not `TaskReassigned`: the run is only Added in the
   hand-over's unit of work, so a query for the active run cannot see it, while the event carries its id. Rejected: querying.
2. `TaskReassignedActivityHandler` skips human -> agent so the hand-over writes exactly one entry (C14).
3. The `AgentHandover` instruction excerpt is the one free text an entry stores (C14 asks for it), one line, <= 140 with `…`.
4. `AgentStageCompleted` carries tokens and model but no cost: the run cost is on `AgentRunFinished`; a per-stage cost would be
   counted twice.
5. `followUp` travels through the scoped `PipelineFollowUps` (first note per run, `not-applied:<code>`); the dispatcher's
   type-name order runs `Agents.Choreography` before `Tasks.Activity`. Rejected: a second entry or editing an append-only entry.
6. `TaskCommands` reads the current assignee before the guard only to choose the path; both paths run the full 404/412 guard.
7. Race vs version: after `PreconditionFailed` the service discards and re-queries; an active run -> 409
   `Agents.RunAlreadyActive`, else 412. Rejected: always 409.
8. First assignment assigns the caller first (timeline `Assigned` then `AgentHandover`), note defaults to "First assignment".
9. Row 1 does not move a task no longer assigned to the agent (the pipeline handler's start check fails the run, C23).
10. Row 4 hands back to the delegator = the human who made the last hand-over to the agent; note = headline + " Question: " +
    planner question, capped at 4000; without a delegator the task stays and `followUp` records `Tasks.AssigneeRequired`.
11. Memory names people by kind ("a human", "the agent"), never by name or id.
12. The memory provider returns raw text; the builder escapes it (untrusted), but the budget is measured on the escaped text.
13. `AddTaskMemory` registers through a factory with fallbacks (`CharacterTokenEstimator`, default share) because only the Worker
    binds `AgentRuntimeOptions`; the Api's DI validation still passes.
14. Dependency convention allowances: `Agents.Handover` -> Tasks, Projects; `Agents.Memory` -> Tasks; `Agents.Choreography` ->
    Tasks (ADR 0127/0128).
15. The summary's hand-over is the last reassignment to the agent at or before the run was queued (fallback: the last one).

## Requests for changes outside owned files

- `docs/adr/README.md` (lead-only): add index lines for 0127 (`0127-agent-handover-service.md`, "Agent hand-over service:
  pre-check order, first assignment, agent -> human refusal") and 0128 (`0128-task-memory-summary-writer-composer-provider.md`,
  "Task memory: summary writer, composer and memory provider"), both Accepted.
- WS2: the pipeline handler should take `ITaskMemoryProvider` and append `Build(task, BudgetFor(callBudget))` when not null to
  each stage's sections (same as the analyst hook).
- Lead: `DomainServiceCollectionExtensions.AddDomain` gained `AddAgentHandover()`, `AddTaskMemory()`, `AddAgentChoreography()`
  (own registrations, allowed for WS0-WS3); reconcile with WS2/WS3 registrations.
- Lead: test files touched outside the listed folders, needed by the change: `Domain.Tests/Tasks/Commands/TaskCommandsTests.cs`
  (501 tests replaced by delegation tests), `Domain.Tests/Agents/Analyst/AnalystHarness.cs` (passes the memory provider),
  `Domain.Tests/Common/Conventions/DependencyConventionTests.cs` (allowances of DECISION 14).
