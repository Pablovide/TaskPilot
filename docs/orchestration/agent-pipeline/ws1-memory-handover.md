# WS1 - Task memory, hand-over and choreography (agent: Claude Code)

Read `docs/orchestration/agent-pipeline/shared-rules.md` first: it is part of this brief. Work in the worktree Orca gave you
(branched from `feat/agent-pipeline` after WS0 was integrated: WS0's records, ports, errors, activity types and contract are in).
ADRs: 0127-0128. WS2 (pipeline handler), WS3 (infra + agents API), WS4 (web) and WS5a (stub) work in parallel.

## You OWN (exclusive)

- `src/TaskPilot.Domain.Impl/Agents/Memory/**` (new): `ITaskMemoryProvider` + `TaskMemoryProvider` (C17),
  `TaskSummaryComposer` (C15, pure).
- `src/TaskPilot.Domain.Impl/Agents/Handover/**` (new): `AgentHandoverService : IAgentAssignment` (C12, C13), its registration.
- `src/TaskPilot.Domain.Impl/Agents/Choreography/**` (new): `StartTaskOnRunStarted`, `SendTaskToReviewOnRunSucceeded`,
  `HandBackTaskOnMissingContext`, `FlagTaskBlockedOnRunEscalated`, `CancelRunOnTaskBlocked`, `AddRunSummaryOnPipelineRunFinished`
  (P5, C15, C16).
- `src/TaskPilot.Domain.Impl/Tasks/Activity/**`: new handlers `AgentStageCompletedActivityHandler`,
  `AgentHandoverActivityHandler` (and the change to `TaskReassignedActivityHandler` so human -> agent writes only
  AgentHandover, C14), `SummaryAddedActivityHandler`; `AgentRunFinishedActivityHandler` data additions (`profile`,
  `reviewCycles`, `followUp`).
- `src/TaskPilot.Domain.Impl/Tasks/Commands/TaskCommands.cs` (AssignAsync delegates agent paths to `IAgentAssignment`, removes
  `AgentHandOverNotImplemented`), `TaskCommandErrors.cs`.
- `src/TaskPilot.Api/Controllers/Tasks/TasksController.cs` AssignTask action (202 with the AgentRun body + `Location` of
  GetAgentRun, 200 otherwise; remove the 501 branch) and its Api mapping; `Api/Contracts/Tasks/**` mappings you need.
- `src/TaskPilot.Domain.Impl/Agents/Analyst/AnalystRunHandler.cs`: ONLY the memory hook (add the memory section from
  `ITaskMemoryProvider`; nothing else changes) and the 3.6 golden prompt example's memory part.
- Tests in `src/TaskPilot.Domain.Tests/Agents/{Memory,Handover,Choreography}/**`, `Domain.Tests/Tasks/Activity/**` for your
  handlers, `Api.Tests` for AssignTask mapping.
- Docs: `docs/architecture/state-machines/task-status.md` (rows 1, 2, 4, 5, 6, 7 built; G2, G4, G7 resolved per P3/P5; row 7 is
  not a handler), `docs/architecture/state-machines/refinement-round.md` (memory in the analyst prompt),
  `docs/domain/activity.md` (C14 types and data, the G6 query per stage), ai-layer.md "Memory section" subsection, ADRs 0127
  (hand-over service and pre-check order, first assignment, agent -> human refusal) and 0128 (task memory: summary writer,
  composer, memory provider), `docs/orchestration/agent-pipeline/ws1-report.md`.

NOT yours: domain contracts (WS0, request changes), PipelineRunHandler, prompts, session (WS2), read stores and agents
controllers (WS3), web (WS4).

## Work

1. **Hand-over (P3, C12, C13).** Implement `AgentHandoverService` with the exact pre-check order of C13, one unit of work
   (`Assign` for a first assignment, `Reassign`, `AgentRun.Queue(Pipeline, provider.MaxTokensPerRun, RunLimits with the
   configured `PipelineOptions.Profile`, Actor.Human(caller))`), publish `RunAgentRun` after commit through
   `IAgentRunDispatcher` (as `AnalystRunQueuer` does), map the filtered-index race to `Agents.RunAlreadyActive`. Agent -> human:
   `Tasks.AgentRunActive` while a Queued/Running run exists, otherwise `Reassign`. TaskCommands delegates; the controller maps.
2. **Memory (P4, C15, C17).** `TaskSummaryComposer.Compose(run, task, reassignment)` -> body (<= 4000, fixed labels, plain text)
   and `Headline`; `AddRunSummaryOnPipelineRunFinished` (idempotent by RunId, outcome mapping of C15); `TaskMemoryProvider.Build`
   (order, budget, drop rules of C17; content escaped by the builder because the section is untrusted). The analyst hook.
3. **Choreography (P5, C16).** The five handlers; idempotent; business failures -> `IAgentRunLog.Warning` + `followUp` on the
   AgentRunFinished entry; row 6 only for a human block, via `RequestCancellation`.
4. **Activity (C14).** The three handlers and the AgentRunFinished additions.

## Tests you must add (named)

Domain.Tests:
- Hand-over: `Handover_ArchivedProject_409_First`, `Handover_NoProvider_409_ProviderNotConfigured`,
  `Handover_RepositoryNotSynced_409`, `Handover_TaskInBacklogOrReviewOrDone_409_AgentHandoverNotAllowed`,
  `Handover_Blocked_409_TasksBlocked`, `Handover_ActiveRun_409_RunAlreadyActive`, `Handover_PreChecks_RunInContractOrder`
  (a task failing several checks answers the first), `Handover_MissingInstruction_400`,
  `Handover_QueuesPipelineRun_InOneUnitOfWork_ThenPublishesAfterCommit`, `Handover_CopiesProfileAndBudget`,
  `Handover_IndexRace_MapsToRunAlreadyActive`, `FirstAssignmentToAgent_AssignsCallerThenReassigns_DefaultContextNote`,
  `AgentToHuman_WithActiveRun_409_AgentRunActive`, `AgentToHuman_WithoutActiveRun_Reassigns`,
  `HumanToHuman_Unchanged`.
- Memory: `Memory_NoHistory_ReturnsNull`, `Memory_LatestHandover_AlwaysInFull`, `Memory_NewestThreeSummariesFull_OlderAsHeadlines`,
  `Memory_EarlierReassignments_AsOneLiners`, `Memory_OverBudget_DropsOldestFirst`, `Memory_SectionIsUntrusted_AndEscapedByBuilder`,
  `Memory_GoldenSnapshot` (golden file `Domain.Tests/Agents/Memory/memory.golden.txt`).
- Summary: `Summary_Succeeded_Completed_WithFilesAndReview`, `Summary_EscalatedWithStages_Partial`,
  `Summary_CancelledWithoutStages_Failed`, `Summary_Failed_Failed_WithReason`, `Summary_CappedAt4000_PlainText`,
  `SummaryHandler_WritesOnce_PerRun`, `SummaryHandler_IgnoresAnalystRuns`.
- Choreography: `StartTaskOnRunStarted_ToDoToDoing`, `StartTaskOnRunStarted_AlreadyDoing_NoOp`,
  `SendToReviewOnSucceeded_DoingToReview`, `SendToReviewOnSucceeded_Blocked_RecordsFollowUp_RunStaysSucceeded`,
  `HandBackOnMissingContext_BacklogAndReassignedToDelegator_WithQuestionInNote`,
  `FlagBlockedOnEscalated_KeepsAssignee_UsesRunReason`, `FlagBlockedOnEscalated_AlreadyBlocked_NoOp`,
  `CancelRunOnTaskBlocked_HumanBlock_RequestsCancellation`, `CancelRunOnTaskBlocked_AgentBlock_NoOp`,
  `Choreography_AnalystRuns_Ignored`.
- Activity: `AgentHandover_HumanToAgent_SingleEntry_InstructionExcerpt140`, `Reassign_HumanToHuman_StillReassigned`,
  `AgentStageCompleted_EntryWithModelAndTokens`, `SummaryAdded_Entry`, `AgentRunFinished_PipelineData_ProfileAndLoops`.
- Analyst: `Analyst_PromptIncludesMemory_WhenTaskHasHistory`, `Analyst_NoMemory_PromptUnchanged` (3.6 golden still matches).
Api.Tests: `AssignTask_HandOverToAgent_Returns202_WithRunAndLocation`, `AssignTask_FirstAssignmentToAgent_Returns202`,
`AssignTask_HumanToHuman_Returns200`, `AssignTask_AgentRunActive_Maps409`, `AssignTask_AgentHandoverNotAllowed_Maps409`.
