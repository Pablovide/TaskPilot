# WS1 - Defect F6 + analyst manual retry (agent: Claude Code)

Read `docs/orchestration/post-38-fixes/shared-rules.md` first (part of this brief), then `contract.md` (F4 analyst part, F6, C9,
C11). Work in the worktree Orca gave you (branched from `feat/post-38-fixes` after WS0 was integrated: the domain pieces
`RefinementRound.Supersede`, `StartedByRetry`, the cap rule, `AgentRunTrigger`, `AnalystOptions.MaxManualRounds` and the
QueueAnalystRun `{ mode }` DTO already exist). ADR: 0139.

## You OWN (exclusive)

- `src/TaskPilot.Domain.Impl/Agents/Runs/AnalystRunQueuer.cs`, `AgentRunCommands.cs` (analyst queue path only),
  `src/TaskPilot.Domain.Impl/Agents/Refinement/**`, `src/TaskPilot.Domain.Impl/Agents/Analyst/**` (handler, effects, prompt
  composition of the analyst: previous rounds' questions/answers as history incl. superseded rounds).
- The QueueAnalystRun controller action (body `{ mode }` -> service), nothing else in that controller.
- `web/src/components/task/RefinementSection.tsx` ONLY for the F6 rendering guard if the root cause is there (C11 last sentence);
  otherwise leave it to WS4 and say so.
- Tests: `src/TaskPilot.Domain.Tests/**` for the above (analyst/refinement/queuer test files), `src/TaskPilot.Api.Tests/**` for
  QueueAnalystRun.
- `docs/architecture/agents/analyst.md`, ADR 0139, `docs/orchestration/post-38-fixes/ws1-report.md` (+ `ws1-repro.md` with the
  reproduction evidence).

## Work

1. **Reproduce F6 first.** The lead reproduced the scenarios on the live stack during phase 2 and wrote the evidence (steps,
   SQL output of `RefinementRounds`, `AgentRuns`, `Comments`, `ActivityEntries`, conclusion) to
   `docs/orchestration/post-38-fixes/lead-repro-f6.md` on your base. Read it, confirm the cause by reading every code path that
   writes a RefinementRound and every path that queues an Analyst run (and the web Refinement section's data source), and turn
   each reproduced path into a unit test that fails before your fix. A stack (e2e override + `--profile ai`, provider pointing
   at the stub) may be running on the default ports during your work: you may use it with your own new tasks to confirm the fix
   after rebuilding nothing (it runs the base code), but never change the AI provider configuration (WS2 owns it), never stop
   or rebuild it, never `down -v`. Record your confirmation and any new evidence in `ws1-repro.md`.
2. **Fix the root cause** with a regression test that fails before the fix.
3. **Guards (C11)**: handler start check -> `Cancelled` with `AgentRunReasons.TaskNotInBacklog` (new text); effects re-check
   inside the unit of work before writing round/comment/score -> `Cancelled`, nothing written; `AnswerAsync` queues only when the
   round is still Open and the task is in Backlog; queuer refuses non-Backlog (already) and is the only queue path.
4. **Analyst retry (F4, C9)**: `QueueAsync(taskId, user, mode, now)`: retry supersedes an open round in the same unit of work as
   the queue, sets `Trigger = Retry` (RetryOf = latest analyst run id when any), C9 pre-check order; normal/re-evaluation use the
   chain cap; every path the total cap. Effects create the round with `StartedByRetry` from the run's trigger. The analyst
   prompt keeps previous rounds (superseded ones included) as history.
5. **ADR 0139** "Refinement rounds only from Analyst runs on Backlog tasks; analyst manual retry" (states the invariant, the
   guards, the chain/total caps, history in the prompt). analyst.md updated (retry, caps, cancel reason).

## Tests you must add (named)

Domain.Tests (unit, fakes as the existing analyst tests use):
- `F6_<root-cause-name>_RegressionFailsBeforeFix` (name it after the cause you found; one per reproduced path)
- `Handler_TaskLeftBacklogBeforeStart_CancelsWithTaskNotInBacklog_NoRound`
- `Effects_TaskLeftBacklogBeforeCommit_CancelsAndWritesNothing`
- `Effects_TaskBlockedBeforeCommit_KeepsR102Behaviour_RoundStoredPromotionFails`
- `Answer_LastAnswer_TaskNotInBacklog_DoesNotQueue`
- `Answer_LastAnswer_RoundStillOpen_TaskInBacklog_Queues`
- `Answer_ToClosedRound_FailsNotOpen_DoesNotQueue`
- `Queue_TaskNotInBacklog_FailsInvalidTransition` (existing behaviour pinned)
- `Retry_ReadyRound_QueuesRetryRun`
- `Retry_OpenRoundWithUnansweredQuestions_SupersedesAndQueues`
- `Retry_AfterChainCapReached_Queues`
- `Retry_TotalAtMaxManualRounds_FailsMaxRoundsReached`
- `Retry_PreCheckOrder_ArchivedProviderStatusActiveRunTotal` (theory over the C9 order)
- `Normal_ChainCountsFromLatestRetryRound`
- `Effects_RetryRun_CreatesRoundStartedByRetry`
- `Prompt_IncludesSupersededRoundQuestionsAsHistory`
- `PipelineRun_NeverCreatesRefinementRound` (the pipeline handler/effects have no RefinementRound write path: assert through the
  fakes or a reflection/dependency check, your choice, DECISION)
Api.Tests:
- `QueueAnalystRun_RetryMode_Returns202WithRetryTrigger`
- `QueueAnalystRun_NoBody_IsNormalMode`
- `QueueAnalystRun_InvalidMode_Returns400`

## Extra commands

None beyond the shared ones. Do not start, stop or rebuild Docker stacks.
