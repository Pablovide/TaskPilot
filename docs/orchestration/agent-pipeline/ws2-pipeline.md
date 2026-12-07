# WS2 - Pipeline handler, edits and diff, RecordStageAsync (agent: Claude Code)

Read `docs/orchestration/agent-pipeline/shared-rules.md` first: it is part of this brief. Work in the worktree Orca gave you
(branched from `feat/agent-pipeline` after WS0 was integrated). ADRs: 0129-0131. WS1, WS3, WS4, WS5a work in parallel; WS1 owns
the memory provider (you call `ITaskMemoryProvider`; until WS1 is merged use the port with a test fake, and in production code
depend on the interface only); WS3 owns the LibGit2Sharp `IRepositoryFileReader` (you depend on the port).

## You OWN (exclusive)

- `src/TaskPilot.Domain.Impl/Agents/Pipeline/**` (new): `PipelineRunHandler` (Kind Pipeline), stage plan builders,
  `PipelineOutputValidator` (P6 bounds), `Edits/EditSet` validator + in-memory applier + `UnifiedDiffRenderer`, resume logic,
  stage budget split (C22), `Prompts/planner.v1.md`, `implementer.v1.md`, `reviewer.v1.md` (embedded, same structure and safety
  wording as `analyst.v1.md`, one short generic few-shot each), `PipelineServiceCollectionExtensions` (registration).
- `src/TaskPilot.Domain.Impl/Agents/Runtime/AgentRunSession.cs` (implement `IAgentRunStageRecorder`: side scope, same gate, fresh
  read, lost-run rule, `countUsage: false`, `RecordBaseAsync`) and the one line in `AgentRunExecutor` that passes the recorder into
  `AgentRunContext` (replacing WS0's `NotSupportedStageRecorder`). No other executor, builder or helper change.
- Per-stage Information log through `IAgentRunLog` (run id, attempt, stage, cycle, model, tokens, latency, outcome class); prompts
  and outputs only via `IAgentRunLog.Detail`.
- Tests in `src/TaskPilot.Domain.Tests/Agents/Pipeline/**` and the runtime tests for the recorder.
- Docs: `docs/architecture/agents/pipeline.md` (complete WS0's skeleton: inputs, outputs, limits, failure table per stage, one
  prompt example per stage), ai-layer.md "Pipeline handler" + "RecordStageAsync" subsections, `state-machines/agent-run.md`
  (Minimal profile diagram and table), ADRs 0129 (pipeline handler and stage flow, resume), 0130 (edit model, validation and
  diff), 0131 (per-stage side-scope commit), `docs/orchestration/agent-pipeline/ws2-report.md`.

## Work

1. **Start checks (C23)** then `ResolveBaseAsync` (C11) and `RecordBaseAsync` (C10) unless already recorded (resume).
2. **Planner** (P6/P7): sections task, conversation, memory, repository context (query = title + description + instruction; the
   instruction comes from the latest hand-over to the agent), `planner.v1`; validate bounds; record the stage (`Pass`, or
   `MissingContext` -> run escalates, return `Escalated(MissingContext, AgentRunReasons.MissingContext)`).
3. **Implementer**: plan, steps, FULL content of FilesToChange via `IRepositoryFileReader.ReadAsync` at the base commit (C11
   statuses), memory, review feedback (last reviewer comments + rationale) on loops; `EditSet` validation is part of the
   structured-call `validate` callback so a violation is retried with "edit <n> (<path>): <rule>"; three failures -> the helper
   escalates Blocked (no stage recorded). `MissingContext` as for the planner.
4. **Reviewer**: plan, the rendered unified diff, new content around the edits, memory; record Pass / Bounce (findings) / Blocked.
5. **Loop** per C2; **Succeed** with `ChangeProposal.Create(plan, "", diff, ChangeProposal.TestsNotExecuted, editsJson, base,
   branch, now)` and no effects (choreography does the task moves).
6. **Budget** per C22; **cancellation/heartbeat** as 3.6 (the token propagates; check between stages).
7. **Resume** per C8.
8. **EditSet** (P6, P7): pure strings: Modify (search exactly once; replace may be empty), Create (path absent, content), Delete
   (path present); path rules (no absolute, no `..`, no `.git/`, `/` separators, Excluded / TooLarge / Binary / Invalid from the
   reader rejected), total edited content <= `PipelineOptions.MaxEditBytes`; two edits on the same file applied in order on the
   evolving content; diff with 3 lines of context, `a/` `b/` prefixes, `--- /dev/null` for created and `+++ /dev/null` for deleted
   files, `\ No newline at end of file`, CRLF preserved, `git apply` compatible.

## Tests you must add (named)

- Handler: `Pipeline_HappyPath_PlannerImplementerReviewer_SucceedsWithProposal`, `Pipeline_BounceThenPass_ReviewCyclesOne`,
  `Pipeline_FourBounces_EscalatesReviewLoopLimit` (C2), `Pipeline_PlannerMissingContext_Escalates`,
  `Pipeline_ImplementerMissingContext_Escalates`, `Pipeline_InvalidEdits_RetriedWithSpecificError_ThenBlocked`,
  `Pipeline_TokenBudget_ShrinksThenEscalates`, `Pipeline_ResumeFromNextStage_AfterInterrupt_DoesNotRerunRecordedStages`,
  `Pipeline_CancellationBetweenStages_EndsCancelled`, `Pipeline_StartChecks_FailWithFixedReasons` (archived, not ToDo/Doing,
  blocked, not assigned to the agent, repository not synced), `Pipeline_UsesWorkingBranchHead_WhenCloneHasIt`,
  `Pipeline_RecordsTemplatePerStage`, `Pipeline_ReviewerReceivesDiff_ImplementerReceivesFeedbackOnLoop`,
  `Pipeline_MemorySectionIncluded`, `Pipeline_UntrustedContent_DelimitedNeverInstructions` (an injection text in the task, the
  instruction, a memory summary and a repository file stays inside delimiters and does not change validation).
- Recorder: `RecordStage_SideScope_CommitsAndSurvivesExecutorDiscard`, `RecordStage_RunLost_Throws`,
  `RecordStage_DoesNotDoubleCountUsage`, `RecordBase_SideScope_Idempotent`.
- EditSet: `Modify_SearchOnce_Replaced`, `Modify_SearchMissing_Rejected`, `Modify_SearchAmbiguous_Rejected`,
  `Modify_EmptyReplace_DeletesText`, `Create_ExistingPath_Rejected`, `Create_NewFile_DiffFromDevNull`,
  `Delete_MissingPath_Rejected`, `Delete_DiffToDevNull`, `Path_Traversal_Absolute_Git_Rejected`, `Path_Excluded_Rejected`,
  `Path_TooLargeOrBinary_Rejected`, `TotalSize_OverCap_Rejected`, `TwoEditsSameFile_AppliedInOrder`,
  `Diff_Crlf_Preserved`, `Diff_NoTrailingNewline_Marker`, `Diff_Unicode`, `Diff_ThreeLinesContext_HunkHeaders`,
  `Diff_GitApplyCheck_WhenGitAvailable` (runs `git apply --check` in a temp repo ONLY when a git binary is found, otherwise
  skipped with the reason; production code never calls git).
