# WS0 - Foundation: domain, ports, activity types, API contract (agent: Claude Code)

Read `docs/orchestration/agent-pipeline/shared-rules.md` first: it is part of this brief (section 0, shared rules, report).
Work in the worktree Orca gave you (branched from `feat/agent-pipeline`). You build what WS1 (memory + hand-over), WS2
(pipeline), WS3 (infrastructure + API), WS4 (web) and WS5 (stub + E2E) consume in parallel right after you. You build no
handler, no application service, no controller logic, no screen. ADRs: 0123-0126.

## You OWN (exclusive)

- `src/TaskPilot.Domain.Contracts/Agents/**` (AgentRun, StageExecution, StageOutcome, RunLimits, new PipelineProfile, ChangeProposal,
  AgentRunReasons, AgentErrors, new AgentStageRecorded, PipelineOptions, AgentRuntimeOptions.MemoryShare, Llm stage records
  PlannerOutput / ImplementerOutput / ReviewerOutput + ProposedEdit, EditKind, ReviewComment, the schema catalogue and golden
  schema files, new IRepositoryFileReader + RepositoryBase + RepositoryFileState + FileStatus).
- `src/TaskPilot.Domain.Contracts/Tasks/**` for: TaskSummary.RunId, TaskItem.AddSummary overload + `TaskSummaryAdded` event,
  `SummaryOutcome`, new TaskErrors (C30), ActivityType appends (C14).
- `src/TaskPilot.Domain.Impl/Agents/Runtime/Abstractions/**` (C7: IAgentRunStageRecorder, StageRecord, StageRecordResult,
  AgentRunContext new parameter + `RecordStageAsync` / `RecordBaseAsync` convenience methods). Interfaces and records only.
- `src/TaskPilot.Domain.Impl/Tasks/Commands/IAgentAssignment.cs` (C12: the port only), `AssignTaskInput` (+Instruction),
  `AssignTaskResult` record (C12).
- `src/TaskPilot.Infrastructure.Impl/Persistence/Configurations/**` that your new fields need (RunLimits.Profile, StageExecution
  .PromptTemplate, AgentRun.BaseCommit/Branch, ChangeProposal.EditsJson/BaseCommit/Branch, TaskSummary.RunId). The lead writes
  the migration and regenerates `db/init/010-schema.sql` after you.
- Every caller you break (executor context construction gets a temporary no-op recorder `NotSupportedStageRecorder` that WS2
  replaces; `ChangeProposal.Create` callers in tests; `AgentRunContext` construction in tests; `PlannerOutput` etc. users):
  fix it minimally.
- Tests: `src/TaskPilot.Domain.Tests/**` for all of the above; `src/TaskPilot.Api.Tests/**` parity/contract/schema tests your
  changes touch.
- `docs/api/**` (agents.yaml, tasks.yaml, components, conventions.md error table, dist bundle), the JSON fixture
  `src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json`, `src/TaskPilot.Api/Contracts/**` DTO shapes (records only, so
  runtime-vs-contract parity stays green with the 501 actions still in place; WS1/WS3 implement), `docs/domain/domain-model.md`,
  `docs/db/schema.md`, `docs/architecture/agents/pipeline.md` (skeleton: Purpose, Profile, Stages, Inputs per stage, Outputs per
  stage, Edit rules, Limits, Failure table, Resume, each with the contract facts; WS2 completes it), ADRs 0123-0126,
  `docs/orchestration/agent-pipeline/ws0-report.md`.

NOT yours: memory provider, composer, hand-over service, choreography and activity handlers (WS1); pipeline handler, EditSet,
prompts, session recorder implementation (WS2); file reader implementation, read stores, controllers (WS3); `web/**` (WS4); stub
and specs (WS5); migrations, `db/init/*`, Program.cs (lead).

## Work

1. **Profile and transitions (C2, C3).** `PipelineProfile`, `RunLimits.Profile`, Minimal transition table; Full unchanged
   (existing five-stage tests pass `PipelineProfile.Full`, nothing else in them changes).
2. **Stage outcome MissingContext (C4), usage flag (C5), stage fields and event (C6), base (C10).** `StageOutcome.MissingContext`,
   `AgentRunReasons.MissingContext` and the other C19 reasons, `RecordStage(..., promptTemplate, countUsage)`, `AgentStageRecorded`,
   `AgentRun.BaseCommit/Branch/RecordBase`, new errors.
3. **Proposal (C10).** `ChangeProposal` new fields, new `Create`, `TestsNotExecuted` constant; `Succeed` requires them for Pipeline.
4. **Stage records (C9).** New records; schema catalogue entries and golden schema files regenerated; record the real schema names
   (the stub keys on them) in the report and in pipeline.md.
5. **Task memory domain (C15, C14).** `TaskSummary.RunId`, `TaskItem.AddSummary(author, body, outcome, now, runId = null)` with
   the 4000 cap, `TaskSummaryAdded` event; ActivityType appends 16-18.
6. **Ports (C7, C11, C12, C17 options).** `IAgentRunStageRecorder` + records, `AgentRunContext` change, `IRepositoryFileReader`
   + records, `IAgentAssignment` + `AssignTaskResult`, `PipelineOptions` + `Validate()` (Full rejected with the C18 text),
   `AgentRuntimeOptions.MemoryShare` (0.15, validated in (0,1)). XML docs state the contract (who commits, what is untrusted,
   read-only, never Git write).
7. **Contract (C13, C20, C21, C30, P8, P11).** tasks.yaml AssignTask (202 paths incl. first assignment to the agent, 409 codes in
   C13 order, instruction), activity types and data shapes (C14, `followUp` on AgentRunFinished), BoardActiveRun fields; agents.yaml
   AgentRun fields + `AgentRunStage`, GetAgentRunProposal (no 501), new `DownloadAgentRunProposalPatch`
   (`GET /api/v1/agent-runs/{runId}/proposal/patch`, `text/x-diff`, ProjectAccess, 404s), ListTaskSummaries / AddTaskSummary (no
   501), ApproveAgentRunProposal and checkpoints stay 501; conventions.md rows for every new code. Re-bundle as `docs/api/README.md`
   says (`npx @redocly/cli@latest lint docs/api/openapi.yaml`, bundle to `docs/api/dist/openapi.bundled.yaml`, JSON fixture with
   `--ext json` copied to `src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json`); lint 0 errors 0 warnings. Add the controller
   action for the new operation returning `NotImplementedYet()` with the right attributes so parity is 67/67 (WS3 implements it).
   Update the authorization parity list for the new operation (ProjectAccess).
8. **ADRs.** 0123 pipeline profile and stage outcome MissingContext (C2-C5), 0124 stage records, edits and proposal shape (C6, C9,
   C10), 0125 task memory domain and summaries (C14, C15), 0126 ports for the pipeline and the hand-over (C7, C11, C12, C18).

## Tests you must add (named; a report without them is sent back)

Domain.Tests:
- `MinimalProfile_PassPath_PlannerImplementerReviewer_ThenNextStageNull`
- `MinimalProfile_ReviewerBounce_GoesToImplementer_WhateverFindings`
- `MinimalProfile_FourthBounce_EscalatesReviewLoopLimit_WithThreeCycles` (C2: 9 stages recorded)
- `MinimalProfile_BlockedStage_EscalatesBlocked`
- `MinimalProfile_StageCap_Escalates` (limits with MaxStageExecutions 4)
- `MinimalProfile_ArchitectOrTester_IsWrongStage`
- `FullProfile_DesignFindings_StillGoToArchitect` (Full unchanged)
- `RunLimits_DefaultProfile_IsMinimal`
- `RecordStage_MissingContext_PlannerAndImplementer_EscalatesMissingContextWithFixedReason`
- `RecordStage_MissingContext_OnReviewer_Fails`
- `RecordStage_WithoutCountingUsage_KeepsRunTotalAndBudget`
- `RecordStage_StoresPromptTemplate_AndRaisesAgentStageRecorded`
- `RecordBase_SetsOnce_SameValueIdempotent_DifferentFails`
- `ChangeProposal_Create_RequiresEditsBaseCommitAndBranch`
- `Succeed_Pipeline_KeepsProposalFields`
- `AddSummary_WithRunId_RaisesTaskSummaryAdded`
- `AddSummary_BodyOver4000_Fails`
- `PipelineOptions_Validate_RejectsFullProfile_WithClearMessage`
- `AgentRuntimeOptions_MemoryShare_Validated`
- `StageRecords_SchemaGoldenFiles_MatchCatalogue` (golden schema files for planner/implementer/reviewer)
- one test per new domain error code (C30).
Api.Tests: the contract/parity tests green at 67 operations (runtime-vs-contract, authorization parity incl. the new operation as
ProjectAccess), fixture up to date.

## Extra commands

redocly lint 0/0 and bundle without diff after your last edit; every test green.
