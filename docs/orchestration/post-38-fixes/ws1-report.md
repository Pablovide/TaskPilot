# WS1 report - Defect F6 and analyst manual retry

## Summary

F6 fixed at the root cause: a run whose task left Backlog ends `Cancelled` ("Task left Backlog.") and writes nothing. Analyst
manual retry (`{"mode":"retry"}`), chain and total round caps and superseded rounds as prompt history are implemented.

## Files

- `Domain.Impl/Agents`: Analyst/{AnalystRunHandler, AnalystEffects, AnalystPromptInput}, Refinement/{RefinementChain (new),
  RefinementCommands, RefinementQueries}, Runs/{AnalystRunQueuer, AgentRunCommands}
- `Api/Controllers/Agents/AgentRunsController.cs` (QueueAnalystRun only)
- Outside the owned list (see DECISION): `Domain.Contracts/Agents/Runs/AgentRun.cs`,
  `Domain.Impl/Agents/Runtime/{AgentRunExecutor, Abstractions/AgentRunOutcome}.cs`
- Tests in `Domain.Tests` and `Api.Tests`; `docs/architecture/agents/analyst.md`, ADR 0139, ADR 0119 header

## Decisions implemented (F/C ids)

F4 (analyst part), F6, C9, C11. WS0 requests addressed to WS1: all three done.

## Reproduction and root cause

See `ws1-repro.md` and `lead-repro-f6.md`.

## Tests added (each one named)

- `F6RefinementRoundRegressionTests`: F6ReadyRoundCommittedOnDoingTaskRegressionFailsBeforeFix,
  F6ReevaluationOpensSecondRoundOnDoingTaskRegressionFailsBeforeFix, F6QuestionsRoundOpenedOnToDoTaskRegressionFailsBeforeFix
- `AnalystRunHandlerTests`: HandlerTaskLeftBacklogBeforeStartCancelsWithTaskNotInBacklogNoRound
- `AnalystEffectsTests`: EffectsTaskLeftBacklogBeforeCommitCancelsAndWritesNothing,
  EffectsTaskBlockedBeforeCommitKeepsR102BehaviourRoundStoredPromotionFails, EffectsRetryRunCreatesRoundStartedByRetry,
  PromptIncludesSupersededRoundQuestionsAsHistory
- `RefinementCommandsTests`: AnswerLastAnswerTaskNotInBacklogDoesNotQueue, AnswerLastAnswerRoundStillOpenTaskInBacklogQueues,
  AnswerToClosedRoundFailsNotOpenDoesNotQueue
- `AnalystRunQueuerTests`: QueueTaskNotInBacklogFailsInvalidTransition (renamed)
- `AnalystRetryTests`: RetryReadyRoundQueuesRetryRun, RetryOpenRoundWithUnansweredQuestionsSupersedesAndQueues,
  RetryAfterChainCapReachedQueues, RetryTotalAtMaxManualRoundsFailsMaxRoundsReached,
  RetryPreCheckOrderArchivedProviderStatusActiveRunTotal, RetryWithoutAnyRoundIsANormalQueue,
  NormalChainCountsFromLatestRetryRound, NormalAnsweredOpenRoundAtMaxManualRoundsFailsMaxRoundsReached
- `PipelineRefinementInvariantTests`: PipelineRunNeverCreatesRefinementRound
- `AgentRunExecutorTests`: CancelledOutcomeWithReasonCancelsRunAsAgentAndKeepsReason
- `AgentApiHttpTests`: QueueAnalystRunRetryModeReturns202WithRetryTrigger, QueueAnalystRunNoBodyIsNormalMode,
  QueueAnalystRunInvalidModeReturns400

### Existing assertions changed

| Test | Change | Reason |
|---|---|---|
| TaskNotInBacklogAtStartFailsAndPostsNothing (renamed) | Failed -> Cancelled | C11 |
| TaskMovedDuringTheCallStillStoresTheRoundAndSucceeds | replaced by EffectsTaskLeftBacklogBeforeCommit... | F6 reverses R1-02 for non-Backlog |

## ADRs written or superseded

0139 (Accepted); amends 0119 (header updated) and 0115.

Index row for `docs/adr/README.md`: 0139 Refinement rounds only from Analyst runs on Backlog tasks; analyst manual retry (Accepted)

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean |
| `dotnet test TaskPilot.slnx -c Release` | Domain 2286 passed; Api 798 passed, 14 skipped (live) |
| `web` lint / typecheck / build | NOT RUN: no web file changed |
| live stack | NOT RUN (it runs the base code) |

## DECISION items

- `AgentRun.Cancel` and `AgentRunOutcome.Cancelled` take an optional reason stored in `FailureReason`, and the executor passes it:
  C11 needs a Cancelled run with a reason and no path existed. Rejected: ending it Failed, or a new column.
- The chain cap stops only opening a round (an answered last round is still evaluated); the total cap refuses every queue.
- A retry of a task without rounds is a normal queue.
- Unanswered questions of superseded rounds may be asked again. Rejected: rejecting them, which would escalate a correct retry.
- The prompt's "of at most N" counts from the start of the current chain.
- An Open round left on a task that moved on stays Open.
- The pipeline invariant is a dependency test, not a pipeline scenario.

## Requests for changes outside owned files

- **WS4:** `web/src/lib/api/analyst.ts` `describeRun` shows no reason for a `Cancelled` run; show `reason` when present.
  `RefinementSection` header can read "Rounds 4/3" after a retry (`roundsUsed` is the total, `maxRounds` the chain limit). "Run
  analyst again" cannot use `analyst.canQueue` (that is the normal mode); `maxManualRounds` is not exposed, so show the 409.
- **WS2:** `agent-run.md`: `Cancel(by, now, reason?)`, a Cancelled run may carry a reason. A retry-run `AgentRunQueued` of kind
  Analyst has `previousRunId` possibly null (activity mapping).
- **Lead (docs/api):** the AgentRun `reason` description says "Failed or Escalated"; it is also set on a Cancelled run the agent
  ended.
- **WS5:** an E2E for F6 expects run status `Cancelled`, reason `Task left Backlog.` and no new round.
