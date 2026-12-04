# WS2 report - Pipeline handler, edits and diff, RecordStageAsync

Branch `Pablovide/feat-agent-pipeline-ws2`, commits `4fa6461` (code + tests), `a53349f` (docs + ADRs), plus this report. Never
pushed.

## Summary

Built the Minimal pipeline: `PipelineRunHandler` (start checks C23, base resolve + record C10/C11, Planner -> Implementer ->
Reviewer with the C2 loop, P6 bounds, C22 stage budgets, C8 resume, cancellation between stages, per-stage Information log), the
pure `EditSet` validator / in-memory applier and the Git-format `UnifiedDiffRenderer` (verified by a real `git apply --check` +
`git apply` in a test), the reviewer's changed-content excerpt, the three embedded prompts, `AddPipelineAgent` registration (and
its line in the Worker), and the runtime addition: `AgentRunSession` implements `IAgentRunStageRecorder` (side scope, same gate,
fresh read, lost-run rule, `countUsage: false`, `RecordBaseAsync`); the executor passes the session instead of
`NotSupportedStageRecorder` (one line). All handler tests run through the REAL executor, session, helper, prompt builder and
templates. Every required .NET command is green; web commands NOT RUN (no web file touched, no `node_modules`).

## Files

- `src/TaskPilot.Domain.Impl/Agents/Pipeline/`: `PipelineRunHandler.cs`, `PipelinePromptInput.cs`, `PipelineOutputValidator.cs`,
  `PipelineStageBudget.cs`, `PipelineServiceCollectionExtensions.cs`, `Prompts/{planner,implementer,reviewer}.v1.md`,
  `Edits/{EditSet,EditSetResult,EditPaths,FileChange,LineDiff,UnifiedDiffRenderer,ChangedContentExcerpt}.cs`.
- `src/TaskPilot.Domain.Impl/Agents/Runtime/AgentRunSession.cs` (recorder), `AgentRunExecutor.cs` (one line).
- `src/TaskPilot.Domain.Impl/Agents/Memory/ITaskMemoryProvider.cs` (port stub, see DECISION 1).
- `src/TaskPilot.Worker/Program.cs` (`AddPipelineAgent()`).
- Tests: `src/TaskPilot.Domain.Tests/Agents/Pipeline/{EditSetTests,PipelineRunHandlerTests,PipelineOutputValidatorTests,PipelineHarness}.cs`,
  `src/TaskPilot.Domain.Tests/Agents/Runtime/AgentRunStageRecorderTests.cs`, `Common/Conventions/DependencyConventionTests.cs`
  (allowances, DECISION 9).
- Docs: `docs/architecture/agents/pipeline.md` (completed), `docs/architecture/ai-layer.md` ("Pipeline handler",
  "RecordStageAsync"), `docs/architecture/state-machines/agent-run.md` (Minimal profile diagram + table), ADRs 0129-0131, this
  report.

## Decisions implemented (P/C ids)

P6 (bounds, prompts, few-shots, template per stage), P7 (handler, runtime addition, base, context per stage, EditSet, diff,
success proposal, escalations, budget, cancellation), P9 (per-stage Information log, Detail only for prompts/outputs/diff), C2,
C4 (MissingContext recorded for Planner/Implementer), C5 (`countUsage: false`), C6 (template per stage), C7, C8, C10, C11, C19
(fixed reasons), C22, C23, C29 (no Git call in production code).

## Tests added

Brief names without underscores (DECISION 2).

Handler (`PipelineRunHandlerTests`): `PipelineHappyPathPlannerImplementerReviewerSucceedsWithProposal`,
`PipelineBounceThenPassReviewCyclesOne`, `PipelineFourBouncesEscalatesReviewLoopLimit`, `PipelinePlannerMissingContextEscalates`,
`PipelineImplementerMissingContextEscalates`, `PipelineInvalidEditsRetriedWithSpecificErrorThenBlocked`,
`PipelineTokenBudgetShrinksThenEscalates`, `PipelineResumeFromNextStageAfterInterruptDoesNotRerunRecordedStages`,
`PipelineCancellationBetweenStagesEndsCancelled`, `PipelineStartChecksFailWithFixedReasons` (theory: archived, backlog, blocked,
human assignee, not synced), `PipelineUsesWorkingBranchHeadWhenCloneHasIt`, `PipelineRecordsTemplatePerStage`,
`PipelineReviewerReceivesDiffImplementerReceivesFeedbackOnLoop`, `PipelineMemorySectionIncluded`,
`PipelineUntrustedContentDelimitedNeverInstructions`.

Recorder (`AgentRunStageRecorderTests`): `RecordStageSideScopeCommitsAndSurvivesExecutorDiscard`, `RecordStageRunLostThrows`,
`RecordStageDoesNotDoubleCountUsage`, `RecordBaseSideScopeIdempotent`.

EditSet (`EditSetTests`): `ModifySearchOnceReplaced`, `ModifySearchMissingRejected`, `ModifySearchAmbiguousRejected`,
`ModifyEmptyReplaceDeletesText`, `CreateExistingPathRejected`, `CreateNewFileDiffFromDevNull`, `DeleteMissingPathRejected`,
`DeleteDiffToDevNull`, `PathTraversalAbsoluteGitRejected` (9 cases), `PathExcludedRejected`, `PathTooLargeOrBinaryRejected`,
`TotalSizeOverCapRejected`, `TwoEditsSameFileAppliedInOrder`, `DiffCrlfPreserved`, `DiffNoTrailingNewlineMarker`, `DiffUnicode`,
`DiffThreeLinesContextHunkHeaders`, `DiffGitApplyCheckWhenGitAvailable` (ran here: git on PATH; `GitAvailableFact` skips with the
reason otherwise; only test code starts git).

Extra (`PipelineOutputValidatorTests`): `PlannerBoundsAreTheP6Values`, `ImplementerAndReviewerBoundsAreTheP6Values`,
`StageBudgetSplitsTheRemainderByTheC22Weights`, `AddPipelineAgentRegistersTheHandlerOptionsAndTemplates`.

## ADRs written

- 0129 Pipeline handler: stage flow, budgets and resume - Accepted.
- 0130 Edit model, validation and unified diff - Accepted.
- 0131 Per-stage side-scope commit (RecordStageAsync) - Accepted.

## Verification (after the last code edit)

| Command | Result |
|---|---|
| `src/`: `dotnet build TaskPilot.slnx -c Release` | green, 0 warnings, 0 errors |
| `src/`: `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `src/`: `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 2136/2136 passed (0 skipped, git-apply test ran); Api.Tests 760 passed, 14 skipped (live tests, env vars unset), 0 failed |
| `web/`: `npm run lint`, `typecheck`, `build`, colour grep | NOT RUN: no `web/**` file changed on this branch and the worktree has no `node_modules` |

## DECISION items

1. `ITaskMemoryProvider` did not exist yet (WS1 owns `Agents/Memory/**`); I declared the port with C17's exact signature
   (`PromptSection? Build(TaskItem task, int tokenBudget)`, namespace `TaskPilot.Domain.Agents.Memory`) so production code depends
   on the interface only. On integration WS1's file at the same path wins (add/add conflict: take WS1's). Rejected: a private
   interface in the pipeline namespace (two ports for one thing).
2. Test names drop the brief's underscores (CA1707 is an error; same as WS0 DECISION 1).
3. Edits may only touch the planner's `FilesToChange` (states read once before the call; the validation callback is synchronous).
   Rejected: reading arbitrary edit paths after the answer.
4. "Total edited content" = UTF-8 bytes of `Search + Replace + Content` over all edits (what the model writes). Rejected: size of
   the resulting files (already capped per file by the reader).
5. Create requires non-empty content; a net-empty edit set is refused ("edits: the edits change nothing").
6. LF search on a CRLF file is retried with CRLF (replacement converted), so line ends are preserved.
7. Diff uses Git's extended headers (`diff --git`, `new/deleted file mode 100644`) on top of the `a/` `b/` / `/dev/null` lines;
   verified with real `git apply`. Above 2000 line differences a file's middle renders as removed-then-added.
8. On resume the recorded base is reused (never re-resolved); re-validation failure of recorded edits fails the run
   (`Unexpected`). A run with `NextStage` null on resume (crash after Pass) rebuilds the proposal from the recorded stages.
9. `DependencyConventionTests` (not in my owned list, but its comment asks handler namespaces to add their entries): allowance
   `Agents.Pipeline -> Tasks, Projects`, `Agents.Memory -> Tasks`, and the run-clock read in `PipelineRunHandler` (proposal
   `CreatedAt`), as for the analyst. WS1 may add the Memory entry too: keep one.
10. Repository context is requested on the default branch (null in the request); the edited files come from the exact base.
11. The handler pins the memory section to `name=memory`, untrusted, shrink order 3, whatever the provider returns.
12. Reviewer findings are stored only with a Bounce (normalised, not retried). Blank `missingContext` reads as none. Step and
    comment lengths capped at 1000 / 2000 characters (P6 gives none).
13. Section budgets: prompt budget = stage call budget - MaxOutputTokens (min 1); repository 0.4 and memory 0.15 of it; `files`
    and `diff` are never cut by a section budget (a cut file breaks edits); the helper's guard escalates TokenBudget.
14. A project not found at start fails with the generic reason; a non-RepositoryNotSynced reader failure likewise.
15. `NotSupportedStageRecorder` is kept (WS0's file, still used by the analyst test harness); the executor no longer uses it.
16. Worker registers `AddPipelineAgent()` now; it requires `ITaskMemoryProvider` (WS1) and `IRepositoryFileReader` (WS3) to be
    registered, otherwise resolving the handler list fails for every run kind (see requests).

## Requests for changes outside owned files

- Lead (integration order): merge WS1 (memory provider registration) and WS3 (`IRepositoryFileReader` registration in the
  Worker) together with WS2, or the Worker's handler resolution fails; resolve the `ITaskMemoryProvider.cs` add/add conflict in
  favour of WS1; reconcile `DependencyConventionTests` allowances if WS1 also adds `Agents.Memory`.
- Lead: `docs/adr/README.md` index lines for 0129-0131.
- WS3: the patch download returns `ChangeProposal.Patch` byte for byte (Git format, may contain CRLF lines); GetAgentRunProposal
  can compute file counts with `UnifiedDiffRenderer.Count` or from the patch.
- WS5 (stub): the planner must list every file the implementer edits in `filesToChange` (`README`, `docs/taskpilot-e2e.md`);
  edits outside it are rejected.
