# WS2 - Defect F8 + pipeline retry (agent: Claude Code)

Read `docs/orchestration/post-38-fixes/shared-rules.md` first (part of this brief), then `contract.md` (F4 pipeline part, F8,
C8, C10, C12-C17). Work in the worktree Orca gave you (branched from `feat/post-38-fixes` after WS0 was integrated:
`AgentRunTrigger`, `RetryOf`, `BlockReason.SetByAgent`, `PipelineOptions.WholeFileMaxBytes` / `ImplementerTimeoutSeconds`,
`AgentRunReasons.ProviderTimeout`, the errors, the `RetryAgentRun` DTOs and a 501 controller action already exist). ADRs:
0140-0141.

## You OWN (exclusive)

- `src/TaskPilot.Domain.Impl/Agents/Pipeline/**` (PipelineRunHandler, Edits/EditSet and the matcher, prompts/templates,
  composer of the implementer file sections), `src/TaskPilot.Domain.Contracts/Agents/Llm/**` (EditKind.ReplaceFile, schema
  catalogue, golden schema files), `src/TaskPilot.Domain.Impl/Agents/Runtime/StructuredCallHelper.cs` and the executor's
  terminal-state paths in `AgentRunExecutor.cs` (C15: no run left non-terminal; failureDetail), the choreography handlers
  (`ReturnToDoingOnRetry`), the activity mapping for `AgentRunRetried`, a new `src/TaskPilot.Domain.Impl/Agents/Retry/**`
  (RetryAgentRun service), the `RetryAgentRun` controller action (replace the 501) and the AgentRun DTO mapping of
  `failureDetail`, the Ollama client timeout handling in `src/TaskPilot.Infrastructure.Impl/**/Ollama*` (timeout reported as
  timeout, per-call timeout for the implementer).
- Tests: `src/TaskPilot.Domain.Tests/**` and `src/TaskPilot.Api.Tests/**` for the above; Infrastructure tests for the Ollama
  timeout mapping where they live today.
- `docs/architecture/agents/pipeline.md`, the golden prompt examples under `docs/architecture/agents/`,
  `docs/architecture/state-machines/agent-run.md`, ADRs 0140-0141, `docs/orchestration/post-38-fixes/ws2-report.md` (+
  `ws2-repro.md`).

NOT yours: AgentHandoverService and the memory provider (WS3, which removes the context note); the stub (WS5); web (WS4).

## Work

1. **Reproduction evidence.** The lead ran F8 on the live stack in phase 2 (`--profile ai`, `qwen2.5:3b`, fixture
   `octocat/Spoon-Knife` samples S/M/L per C17, plus the stub's bad-edit scenario) and wrote per attempt: run status, stage
   outcome, escalation kind and reason, validation errors appended to the retry, tokens, latency, timeouts, Worker Debug log
   excerpts, and what "stopped" is in the UI: `docs/orchestration/post-38-fixes/lead-repro-f8.md`. Read it first. A stack (e2e
   override + `--profile ai`) may be running on the default ports during your work, running the base code; you own its AI provider
   configuration during phase 3 (switch it to the Ollama endpoint for a live check and back to the stub endpoint when done; record
   both in your report); never stop, rebuild or `down -v` it. Your fix is proven by unit tests; a live run against the base stack
   cannot show it.
2. **(a) Terminal state and visible reason (C15).** Every exit path of the executor and the pipeline handler ends the run
   terminal with a reason; `failureDetail` (<= 500 chars, sanitized: `Edit #i (path): rule`) is stored and returned. If the
   evidence shows a run stuck Running / Queued, fix that root cause first.
3. **(b) Achievable implementer contract (C12-C14).** Numbered file sections; tolerant matcher (exact -> entity-decoded ->
   normalized unique window, never ambiguous); `ReplaceFile` kind with `WholeFileTooLarge`; retry feedback with the edit index,
   path, rule and top-3 closest lines; line-number prefix stripping (C14a). Golden schema files regenerated; record the schema
   change for the stub in the report.
4. **(c) Budgets and timeouts (C15, C16).** Implementer call uses `ImplementerTimeoutSeconds`; a timeout ends with
   `ProviderTimeout`, not invalid output. Budgets changed only on the lead's evidence (numbers in the report).
5. **Pipeline retry (F4, C10).** `RetryAgentRunService` with the C10 pre-check order and single unit of work (ClearBlock for an
   agent-set block, retry instruction summary, queue with `Trigger = Retry`, `RetryOf`), publish after commit; choreography
   `ReturnToDoingOnRetry`; activity `AgentRunRetried`; controller action.
6. **(d)** If the medium sample still fails for model reasons after (a)-(c) (the lead reruns live in phase 5), that is G6 data.
7. **ADRs** 0140 "Tolerant edit matching, whole-file edits and retry feedback" (C12-C14, C16); 0141 "Pipeline retry: fresh run,
   block author rule, ReturnToDoingOnRetry" (C10). pipeline.md: edit kinds, tolerance rules, error feedback format, retry,
   timeouts; agent-run.md: trigger/retryOf, terminal reasons.

## Tests you must add (named)

Domain.Tests:
- `F8_<root-cause-name>_RegressionFailsBeforeFix` (one per root cause found in the evidence)
- `EditSet_Modify_CrlfFileLfSearch_MatchesAndKeepsCrlf`
- `EditSet_Modify_TrailingWhitespaceDifference_Matches`
- `EditSet_Modify_IndentationDifference_UniqueWindow_MatchesAndReindents`
- `EditSet_Modify_AmbiguousAfterNormalization_FailsSearchAmbiguous`
- `EditSet_Modify_ExactMatchPreferredOverNormalized`
- `EditSet_Modify_LineNumberPrefixesInSearch_StrippedWhenRawFails`
- `EditSet_ReplaceFile_UnderLimit_ReplacesWholeFile`
- `EditSet_ReplaceFile_OverLimit_FailsWholeFileTooLarge`
- `EditSet_ReplaceFile_MissingFile_Fails`
- `RetryFeedback_SearchNotFound_NamesEditIndexPathRule_AndTop3ClosestLines`
- `RetryFeedback_IsDelimitedAndEscaped`
- `ImplementerPrompt_FileSectionsAreLineNumbered`
- `ImplementerCall_Timeout_EscalatesProviderTimeout_NotInvalidOutput`
- `Executor_EveryHandlerExitPath_EndsTerminalWithReason` (theory over the outcomes incl. exceptions)
- `Run_Failed_HasFailureDetail_SanitizedAndCapped`
- `Retry_EscalatedBlockedRun_AgentSetBlock_ClearsBlockAndQueuesRetry`
- `Retry_HumanSetBlock_FailsBlocked`
- `Retry_NotLatestRun_FailsRunNotRetryable`
- `Retry_SucceededOrActiveRun_FailsRunNotRetryable`
- `Retry_AnalystRun_FailsRunNotRetryable`
- `Retry_TaskNotAssignedToAgent_FailsAgentNotAssigned`
- `Retry_PreCheckOrder_FollowsC10` (theory)
- `Retry_WithInstruction_AddsHumanPartialSummary_RetryInstructionPrefix`
- `Retry_InstructionOver4000_FailsValidation`
- `Retry_QueuesFreshRun_TriggerRetry_RetryOfPrevious_PlannerFirst`
- `Choreography_ReturnToDoingOnRetry_ReviewTaskMovesToDoing`
- `Choreography_RetryOnToDo_StartsDoing_OnDoing_NoMove`
- `Activity_RetryRun_ProducesAgentRunRetried`
- `StageRecords_SchemaGoldenFiles_MatchCatalogue` (updated for ReplaceFile)
Api.Tests:
- `RetryAgentRun_Returns202WithNewRun`
- `RetryAgentRun_UnknownRun_Returns404`
- `RetryAgentRun_NotRetryable_Returns409RunNotRetryable`
- `RetryAgentRun_InstructionTooLong_Returns400`
- `GetAgentRun_ReturnsFailureDetailTriggerRetryOf`
