# WS2 report - pipeline fixes

## Summary

F8 is fixed in code (tolerant edits, `replaceFile`, corrective feedback, visible failure detail, timeout reporting) and the
pipeline retry (F4, C10) is implemented. Not verified against a live model.

## Files

- Contracts: `Agents/Llm/` `EditKind`, `ProposedEdit`, `LlmRequest`, `LlmFailure`.
- Domain.Impl: `Pipeline/Edits/` (`SearchMatcher` new, `EditSet`, `EditSetResult`), `PipelineRunHandler`, `PipelinePromptInput`,
  `Prompts/implementer.v2.md` (v1 deleted), `Runtime/` (executor, `StructuredCallHelper`, `AgentRunOutcome`, `PromptPlan`,
  `AgentCallOutcome`), `Agents/Retry/RetryAgentRunService` (new), `Choreography/ReturnToDoingOnRetry` (new),
  `Tasks/Activity/`, service registration, `ProjectAccessCoverage`.
- Infrastructure.Impl: `Ai/MeaiLlmClient`. Api: `AgentRunsController`.
- Docs: `pipeline.md`, `agent-run.md`, `implementer-output.schema.json`, ADRs 0118, 0130, 0140, 0141.

## Decisions implemented

F4 / C10 (retry); F8 / C12, C13, C14 (edits and feedback), C15, C16 (reason, detail, timeouts).

## Reproduction and root cause

From `lead-repro-f8.md`: (1) the edit contract was too hard for a 3B model and the feedback gave nothing to correct with;
(2) the reason shown was generic; (3) there was no way forward after escalation; (4) model quality, which is G6 data. No run was
stuck, none timed out, and the largest used 18.9k of 50k tokens (4.8-63.4 s), so budgets are unchanged.

## Tests added

- `TolerantEditTests`: EditSetModifyCrlfFileLfSearchMatchesAndKeepsCrlf, EditSetModifyTrailingWhitespaceDifferenceMatches,
  EditSetModifyIndentationDifferenceUniqueWindowMatchesAndReindents, EditSetModifyAmbiguousAfterNormalizationFailsSearchAmbiguous,
  EditSetModifyExactMatchPreferredOverNormalized, EditSetModifyLineNumberPrefixesInSearchStrippedWhenRawFails,
  EditSetReplaceFileUnderLimitReplacesWholeFile, EditSetReplaceFileOverLimitFailsWholeFileTooLarge,
  EditSetReplaceFileMissingFileFails, F8NoCorrectiveFeedbackRegressionFailsBeforeFix,
  RetryFeedbackSearchNotFoundNamesEditIndexPathRuleAndTop3ClosestLines, RetryFeedbackIsDelimitedAndEscaped.
- `PipelineFailureReasonTests`: F8InvisibleReasonRegressionFailsBeforeFix, RunFailedHasFailureDetailSanitizedAndCapped,
  ImplementerCallTimeoutEscalatesProviderTimeoutNotInvalidOutput, ImplementerCallCarriesItsOwnTimeout,
  ImplementerPromptFileSectionsAreLineNumbered, ExecutorEveryHandlerExitPathEndsTerminalWithReason.
- `RetryAgentRunServiceTests`: F8NoWayForwardAfterEscalationRegressionFailsBeforeFix,
  RetryEscalatedBlockedRunAgentSetBlockClearsBlockAndQueuesRetry, RetryHumanSetBlockFailsBlocked,
  RetryNotLatestRunFailsRunNotRetryable, RetrySucceededOrActiveRunFailsRunNotRetryable, RetryAnalystRunFailsRunNotRetryable,
  RetryTaskNotAssignedToAgentFailsAgentNotAssigned, RetryPreCheckOrderFollowsC10,
  RetryWithInstructionAddsHumanPartialSummaryRetryInstructionPrefix, RetryInstructionOver4000FailsValidation,
  RetryQueuesFreshRunTriggerRetryRetryOfPreviousPlannerFirst, ChoreographyReturnToDoingOnRetryReviewTaskMovesToDoing,
  ChoreographyRetryOnToDoStartsDoingOnDoingNoMove, ActivityRetryRunProducesAgentRunRetried,
  ActivityAnalystRetryWithoutPreviousRunOmitsPreviousRunId.
- Api: RetryAgentRunReturns202WithNewRun, RetryAgentRunUnknownRunReturns404, RetryAgentRunNotRetryableReturns409RunNotRetryable,
  RetryAgentRunInstructionTooLongReturns400, GetAgentRunReturnsFailureDetailTriggerRetryOf,
  RequestTimeoutOfTheCallWinsAndIsReportedAsTimeout.

Existing assertions changed, because the behaviour changed on purpose: `EditSetTests` (violation format),
`PipelineRunHandlerTests` (`implementer.v2`, retry message, numbered files), `StageRecordSchemaTests` (four edit kinds),
dependency, access-coverage and authorization-parity lists (the new retry operation), `MeaiLlmClientTests` (caller-side
cancellation is not a timeout).

## ADRs written or superseded

0140 and 0141 written. 0118 and 0130 marked as amended by 0140. None superseded.

## Verification

| Command (from `src/`) | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test TaskPilot.slnx -c Release` | Domain 2311 passed; Api 800 passed, 14 skipped (live tests) |
| web lint / typecheck / build | NOT RUN: no web file changed |
| live Ollama check | NOT RUN: the base stack cannot show the fix; the running stack was not touched |

## DECISION items

- DECISION: implementer template bumped to v2.
- DECISION: the API reports `ReplaceFile` truthfully; the contract enum has to gain it.
- DECISION: a timeout is `LlmFailure.IsTimeout`, no new error code, not retried; pipeline escalates Blocked, analyst fails. Only
  the client's own timer counts.
- DECISION: `FailureDetail` is the first line of the last violation, or a fixed schema text.
- DECISION: `replaceFile` content is repaired (copied line numbers, escaped markup, line ends, final line end).
- DECISION: closest-line similarity uses the first 5 search lines; line-number prefixes are stripped only when every non-blank
  search line has one.
- DECISION: the "latest run" for a retry is of any kind; the instruction summary body is cut to 4000; 3 save attempts.
- DECISION: the DTO's `[StringLength(4000)]` stays, so an over-long instruction is rejected before the 404 check and counted
  untrimmed.

## Requests for changes outside owned files

- **Lead:** add `ReplaceFile` to the `EditKind` enum in `docs/api/modules/agents.yaml` (`[Modify, Create, Delete]`), re-bundle,
  regenerate the fixture; ADR README rows for 0140 and 0141; `docs/architecture/ai-layer.md` `implementer.v1` to `v2`;
  `running-locally.md` config keys.
- **WS4:** add `"ReplaceFile"` to `EditKind` in `web/src/lib/api/types.ts`.
- **WS5:** the stub edit kind is `replaceFile`; file sections are numbered, the retry feedback format changed, the template is
  `implementer.v2`.
- **Merge note:** keep WS1's optional Cancelled reason; this branch's executor and `AgentRunOutcome` changes (`Detail`) are
  additive to it.
