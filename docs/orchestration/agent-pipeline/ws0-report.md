# WS0 report - Foundation (domain, ports, activity types, API contract)

Branch `Pablovide/feat-agent-pipeline-ws0`, commits `3411954` (domain), `83a0033` (contract), plus the docs/report commit.
Never pushed.

## Summary

Built what WS1-WS5 consume: the pipeline profile (Minimal default, Full unchanged) and its transitions, the MissingContext stage
outcome, stage recording with template / usage flag / `AgentStageRecorded`, the run base (`BaseCommit`, `Branch`, `RecordBase`), the
new proposal shape, the planner / implementer / reviewer records with regenerated golden schemas, the task memory domain
(`TaskSummary.RunId`, 4000 cap, `TaskSummaryAdded`, activity types 16-18), the ports (`IAgentRunStageRecorder`,
`IRepositoryFileReader`, `IAgentAssignment`), `PipelineOptions` and `MemoryShare`, the EF configurations, the OpenAPI contract
(67 operations, new `DownloadAgentRunProposalPatch` as a 501 stub), the DTO shapes, ADRs 0123-0126, the pipeline.md skeleton, and
the domain model / schema docs. Every required .NET command and the Redocly checks are green. The web commands are NOT RUN: no web
file was touched and the worktree has no `node_modules`.

## Files

- Domain.Contracts/Agents/Runs: `PipelineProfile.cs` (new), `RunLimits.cs`, `StageOutcome.cs`, `AgentRunReasons.cs`,
  `AgentErrors.cs`, `StageExecution.cs`, `AgentStageRecorded.cs` (new), `AgentRun.cs`, `ChangeProposal.cs`, `PipelineOptions.cs`
  (new), `AgentRuntimeOptions.cs`.
- Domain.Contracts/Agents/Llm: `PlannerOutput.cs`, `ImplementerOutput.cs` (+ `ProposedEdit`, `EditKind`, `ReviewComment`),
  `ReviewerOutput.cs`, `IRepositoryFileReader.cs`, `RepositoryBase.cs`, `RepositoryFileState.cs` (+ `FileStatus`),
  `Schemas/LlmOutputSchemas.cs`; golden files `docs/architecture/ai-schemas/{planner,implementer,reviewer}-output.schema.json`.
- Domain.Contracts/Tasks: `TaskSummary.cs`, `TaskItem.cs` (`AddSummary`), `TaskSummaryAdded.cs` (new), `TaskErrors.cs`,
  `Activity/ActivityType.cs`, `BoardActiveRunReadModel`.
- Domain.Impl: `Agents/Runtime/Abstractions/IAgentRunStageRecorder.cs` (+ `StageRecord`, `StageRecordResult`),
  `AgentRunContext.cs`, `Agents/Runtime/NotSupportedStageRecorder.cs` (new), `AgentRunExecutor.cs` (one argument);
  `Tasks/Commands/IAgentAssignment.cs`, `AssignTaskResult.cs`, `AssignTaskInput` (+Instruction).
- Worker: `AgentWorkerServiceCollectionExtensions.cs` (binds `Agents:Memory:Share`).
- Infrastructure.Impl/Persistence/Configurations: AgentRun, ChangeProposal, StageExecution, TaskSummary configurations.
- Api: `Contracts/**` (AgentRunStageDto + detail DTOs, ChangeProposalDto, ProposalFileDto, TaskSummaryDto.RunId,
  AddTaskSummaryRequest, AgentRunResponse, BoardActiveRun, AgentMappings, BoardMappings; StageExecutionDto, ReviewerFinding,
  TaskSummaryList removed), `TaskMemoryController.ListTaskSummaries` (CursorPage, still 501), `AgentRunsController.
  DownloadAgentRunProposalPatch` (501 stub).
- Contract: `docs/api/{openapi.yaml, paths/agents.yaml, paths/tasks.yaml, conventions.md, coverage.md}`, `docs/api/dist/
  openapi.bundled.yaml`, `src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json`.
- Docs: `docs/domain/domain-model.md`, `docs/db/schema.md`, `docs/architecture/agents/pipeline.md` (skeleton), ADRs 0123-0126,
  this report.
- Tests: see below, plus the callers fixed (RunTestData, ChangeProposalTests, LlmJsonTests, LlmContractTests, LlmResultTests,
  AgentRunPipelineTests, ActivityTypeTests, AgentRunReasonsTests, AgentRunSuccessCommitTests, analyst harness / handler tests,
  LiveOllamaTests, AuthorizationParityTests).

## Decisions implemented (P/C ids)

P2, P4, P6, P7, P8, P9, P11; C2 (Minimal loop rule, 4th bounce escalates with 3 cycles), C3 (profile + Validate), C4
(MissingContext Planner/Implementer only, fixed reason), C5 (`countUsage`), C6 (`PromptTemplate`, `AgentStageRecorded` before the
status change), C7 (stage recorder port + context methods), C9 (records, catalogue, golden files), C10 (base, proposal fields,
`TestsNotExecuted`), C11 (`IRepositoryFileReader`), C12 (`IAgentAssignment`, `AssignTaskResult`, Instruction), C13 (AssignTask
contract, 409 order), C14 (activity types 16-18 + data shapes), C15 (summary RunId, cap, event), C17/C18 (`PipelineOptions`,
`MemoryShare`), C19 (reasons), C20/C21 (AgentRun / stage / proposal API shape, patch download), C30 (new error codes + conventions
rows).

## Tests added

Domain.Tests (brief names without underscores, see DECISION 1):
- `Agents/Pipeline/PipelineProfileTests`: `MinimalProfilePassPathPlannerImplementerReviewerThenNextStageNull`,
  `MinimalProfileReviewerBounceGoesToImplementerWhateverFindings`, `MinimalProfileFourthBounceEscalatesReviewLoopLimitWithThreeCycles`
  (9 stages), `MinimalProfileBlockedStageEscalatesBlocked`, `MinimalProfileStageCapEscalates` (MaxStageExecutions 4),
  `MinimalProfileArchitectOrTesterIsWrongStage`, `FullProfileDesignFindingsStillGoToArchitect`, `RunLimitsDefaultProfileIsMinimal`.
- `Agents/Pipeline/StageRecordingTests`: `RecordStageMissingContextPlannerAndImplementerEscalatesMissingContextWithFixedReason`,
  `RecordStageMissingContextOnReviewerFails`, `RecordStageMissingContextOnFullProfileArchitectOrTesterFails`,
  `RecordStageWithoutCountingUsageKeepsRunTotalAndBudget`, `RecordStageCountingUsageStillAddsAndChecksTheBudget`,
  `RecordStageStoresPromptTemplateAndRaisesAgentStageRecorded`, `RecordStageEscalatingStageRaisesTheStageEventBeforeTheStatusChange`,
  `RecordStagePromptTemplateOverTheColumnCapThrows`, `RecordBaseSetsOnceSameValueIdempotentDifferentFails`,
  `RecordBaseOnlyWhileRunningOnAPipelineRunWithAFullCommitId`, `ChangeProposalCreateRequiresEditsBaseCommitAndBranch`,
  `SucceedPipelineKeepsProposalFields`, `SucceedPipelineBeforeTheReviewerPassedIsRefused`.
- `Agents/Pipeline/PipelineOptionsTests`: `PipelineOptionsDefaultsAreTheC18Values`,
  `PipelineOptionsValidateRejectsFullProfileWithClearMessage`, `PipelineOptionsValidateRejectsEachInvalidValue`,
  `PipelineOptionsValidateRejectsAnUndefinedProfile`, `AgentRuntimeOptionsMemoryShareValidated`.
- `Agents/Pipeline/PipelineErrorsTests` (one per new C30 code): `AgentHandoverNotAllowedIsA409`, `AgentRunActiveIsA409`,
  `SummaryBodyTooLongIsA400`, `SummaryOutcomeRequiredIsA400`, `ProposalNotFoundIsA404`,
  `StageCannotAskForContextIsADomainValidationError`, `BaseAlreadyRecordedIsADomainConflict`.
- `Agents/Pipeline/StageRecordSchemaTests`: `StageRecordsSchemaGoldenFilesMatchCatalogue`,
  `PlannerSchemaHasTheC9MembersAndANullableQuestion`, `ImplementerSchemaEditsAreClosedObjectsWithTheThreeKinds`,
  `ReviewerSchemaNeverOffersMissingContext`, `ImplementerOutputParsesAndRoundTripsCamelCase`, `NullableMembersMustStillBeStated`.
- `Tasks/TaskItems/TaskSummaryRunTests`: `AddSummaryWithRunIdRaisesTaskSummaryAdded`,
  `AddSummaryByAHumanHasNoRunIdAndStillRaisesTheEvent`, `AddSummaryBodyOver4000Fails`, `AddSummaryBodyIsTrimmedBeforeTheCap`.

Api.Tests: runtime-vs-contract and authorization parity green at 67 operations (`DownloadAgentRunProposalPatch` ProjectAccess,
listed as pending "task 3.8 (WS3)"); fixture regenerated.

## ADRs written

- 0123 Pipeline profile and the MissingContext stage outcome (C2-C5) - Accepted.
- 0124 Stage records, structured edits and the proposal shape (C6, C9, C10) - Accepted.
- 0125 Task memory domain: run summaries and the summary event (C14, C15) - Accepted.
- 0126 Ports for the pipeline and the hand-over (C7, C11, C12, C18) - Accepted.

## Verification (after the last edit)

| Command | Result |
|---|---|
| `src/`: `dotnet build TaskPilot.slnx -c Release` | green, 0 warnings, 0 errors |
| `src/`: `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `src/`: `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 2083/2083 passed; Api.Tests 760 passed, 14 skipped (live tests, env var unset), 0 failed |
| `npx @redocly/cli@latest lint docs/api/openapi.yaml` | valid, 0 errors, 0 warnings |
| bundle to `docs/api/dist/openapi.bundled.yaml` and `--ext json` to the fixture | regenerated, `git status` shows no diff |
| `web/`: `npm run lint`, `npm run typecheck`, `npm run build`, colour grep | NOT RUN: no `web/**` file changed on this branch (`git diff --stat 146021b HEAD -- web` empty) and the worktree has no `node_modules` (eslint/tsc/next not found); installing was out of scope |

## DECISION items

1. Test names drop the brief's underscores: analyzer CA1707 is an error and suppressing it is forbidden. Same words, same order.
   Alternative (a pragma or editorconfig exception) rejected because it would suppress an analyzer.
2. Event timestamp is `OccurredAt`, not the `At` named in C6/C14: `IDomainEvent` requires it. Rejected: a second property.
3. Catalogue / golden names stay `planner-output`, `implementer-output`, `reviewer-output` (the existing kebab convention) instead
   of C9's `planner_output`; the provider-side schema name is the type name (`PlannerOutput`, `ImplementerOutput`,
   `ReviewerOutput`). Ollama `/api/chat` sends only the schema body in `format`, so **WS5's stub should detect the stage by schema
   properties** (`steps` -> planner, `edits` -> implementer, `comments` -> reviewer) or by template text. Rejected: renaming every
   catalogue entry and golden file.
4. Schema transform: every property required, nullable via a `"null"` union; the `StageOutcome` enum in schemas omits
   `missingContext` (asked through the `missingContext` text instead). Matches the strict binder (required constructor parameters).
5. `AssignTaskResult.Run` is the `AgentRun` aggregate: no run read model exists in the domain. Rejected: inventing a read model
   that the API layer already maps.
6. `NotSupportedStageRecorder` throws instead of a silent no-op, so a pipeline run can never "succeed" without recording until WS2
   replaces it in the executor; the analyst never calls it.
7. `RunTestData` defaults to Full limits so the existing five-stage tests stay unchanged; Minimal tests pass the profile
   explicitly; `AgentRunSuccessCommitTests` uses the three-stage path.
8. Column `Limits_Profile` follows C3 literally (sibling limit columns use other names); no `HasDefaultValue` (EF sentinel warning;
   the migration sets the default 0).
9. `AgentRunStageDto.Detail` is mapped as `null` until WS3 deserializes stage outputs; the shape is in the contract.
10. `DownloadAgentRunProposalPatch` is a 501 stub (`[Produces("text/x-diff")]`), in the parity pending list for WS3.
11. `BoardActiveRunReadModel` gains `NextStage` and `ReviewCycles` as optional trailing parameters so existing read stores compile.
12. `ChangeProposal.Create` requires plan, patch, edits JSON, a 40-hex base (lowercased) and a branch for every proposal.
13. `RepositoryBase` carries strings (commit, branch, default branch), not value objects, to stay a plain port record.
14. `TaskSummary.RunId` has no foreign key (Tasks never references Agents tables); indexed.
15. `AgentRunPipelineTests` filter events with `OfType<AgentRunStatusChanged>()` since stages now raise `AgentStageRecorded`.
16. `AgentErrors.PipelineNotCompleted` / `ProposalInvalid` texts updated to the Minimal pipeline wording.

## Requests for changes outside owned files

- Lead:
  - EF migration + `db/init/010-schema.sql` regeneration: `AgentRuns.Limits_Profile` (int, default 0), `AgentRuns.BaseCommit`
    char(40) + `Branch`, `ChangeProposals.EditsJson` / `BaseCommit` / `Branch`, `StageExecutions.PromptTemplate` nvarchar(100),
    `TaskSummaries.Body` nvarchar(4000) + `RunId` + index, the check constraints for `ActivityType` (16-18) and `StageOutcome` (3).
  - `docs/adr/README.md` index lines for 0123-0126.
  - Bind and validate `PipelineOptions` (`Agents:Pipeline:*`) at Api and Worker startup (Program/DI).
  - Remove the analyst-era `AgentHandOverNotImplemented` path once WS1 lands.
- WS1: drop the controller's 501 hand-over branch; `TaskCommands` delegates agent paths to `IAgentAssignment`.
- WS2: implement `IAgentRunStageRecorder` in `AgentRunSession` and replace `NotSupportedStageRecorder` in `AgentRunExecutor`;
  complete `docs/architecture/agents/pipeline.md`.
- WS3: fill `NextStage` / `ReviewCycles` in the board read store, stage `Detail` in GetAgentRun, implement
  `DownloadAgentRunProposalPatch` and remove it from the parity pending list.
- WS5: stub stage detection by schema properties (DECISION 3).
