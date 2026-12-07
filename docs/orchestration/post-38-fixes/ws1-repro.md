# WS1 - F6 reproduction confirmation

Live evidence (steps, SQL): `lead-repro-f6.md`. This file records the confirmation by code reading and by unit tests.

## Code paths

- Writers of `RefinementRound`: `AnalystEffects` (create, evaluate), `RefinementCommands` (answer, confirm score), now
  `AnalystRunQueuer` (supersede). Creation: `AnalystEffects` and the demo seeder only. No pipeline, hand-over or choreography type
  receives `IRefinementRoundRepository`.
- Queuers of an Analyst run: `AnalystRunQueuer` only, called by `AgentRunCommands` (QueueAnalystRun) and `RefinementCommands`
  (last answer).
- Web: `RefinementSection` renders only `useRefinementRounds` items; comments are used only as the text of linked answers. No web
  cause, so the file is untouched (left to WS4).

## Root cause

`AnalystRunHandler` checked Backlog only at run start; `AnalystEffects` stored the round on the fresh task whatever its status
(intended by 3.6 review 1 R1-02). A human moving the task during the model call got a round on a ToDo or Doing task.

## Unit tests, run on the base code (c4cfe2a) before the fix

`dotnet test TaskPilot.Domain.Tests -c Release --filter F6`: 3 failed, 0 passed, each `Expected: Cancelled, Actual: Succeeded`.

| Test | Path |
|---|---|
| F6ReadyRoundCommittedOnDoingTaskRegressionFailsBeforeFix | S1 |
| F6ReevaluationOpensSecondRoundOnDoingTaskRegressionFailsBeforeFix | S2 (the reported defect) |
| F6QuestionsRoundOpenedOnToDoTaskRegressionFailsBeforeFix | S4 |

All three pass after the fix. S3 (answering an open round on a Doing task) created no round and is not F6; it is pinned by
`AnswerLastAnswerTaskNotInBacklogDoesNotQueue`.

## Live stack

NOT RUN: the running stack has the base code, so it cannot show the fix. End-to-end confirmation belongs to the E2E specs
(`[stub:analyst-late]`, C23).
