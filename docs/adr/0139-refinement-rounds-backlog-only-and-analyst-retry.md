# ADR 0139 - Refinement rounds only from Analyst runs on Backlog tasks; analyst manual retry

- Status: Accepted
- Date: 2026-12-07
- Amends: ADR 0119 (review 1 R1-02, for a task that left Backlog), ADR 0115 (a Cancelled outcome may carry a reason)

## Context

F6: a second refinement round appeared on a task already moved to Doing. The handler checked Backlog only when the run started,
and the effects stored the round on whatever status the task had after the model call (R1-02 chose that on purpose). The window is
as long as the model call, and the automatic re-evaluation after the last answer opens it just when the human moves the task on.
F4 adds a manual "Run analyst again".

## Decision

**Invariant.** A refinement round is created or evaluated by an Analyst run only while its task is in Backlog, both when the run
starts and when its effects are committed. The pipeline, the hand-over and the choreography never write rounds.

**Guards.**
- `AnalystRunHandler` at start, and `AnalystEffects` on the fresh task before any write: not in Backlog -> the run ends
  `Cancelled` with `Task left Backlog.`; no round, comment or score. A move between that read and the commit conflicts on the task,
  so the effects run again and cancel.
- A task blocked during the call but still in Backlog keeps R1-02: the round is stored and the promotion fails.
- `AnswerRefinementQuestion` queues only when the round is still Open and the task is in Backlog; otherwise
  `reevaluationQueued = false` without a reason.
- `AnalystRunQueuer` is the only path that queues an Analyst run and refuses a task outside Backlog.
- `AgentRun.Cancel` and `AgentRunOutcome.Cancelled` take an optional reason, stored in `FailureReason`.
- An Open round left on a task that moved on stays Open: the UI offers no answer box outside Backlog, and it is evaluated or
  superseded if the task returns.

**Retry and caps** (columns and domain rules: ADR 0138).
- `QueueAnalystRun {"mode":"retry"}` supersedes an Open round in the unit of work that queues the run, with `Trigger = Retry` and
  `RetryOf` = the latest analyst run. Without any round it is a normal queue.
- `MaxRounds` limits the automatic chain (rounds since, and including, the latest one opened by a retry): it stops only opening a
  round. `MaxManualRounds` limits all rounds of a task and refuses every queue.
- Superseded rounds stay in the prompt as history, marked as superseded. A question nobody answered before the retry may be asked
  again; every other earlier question is still rejected.

## Options considered

- Store the round and hide it in the UI: rejected, it still posts agent comments on a task in progress.
- End the run `Failed`: rejected, nothing failed; the human moved on.
- Close the open round when the task leaves Backlog: rejected, it couples every move to refinement and loses open questions.
- Check the pipeline invariant by running pipeline scenarios: rejected for a dependency test (no pipeline, hand-over or
  choreography type receives the round repository), which covers every scenario.

## Consequences

The tokens of a cancelled run are spent and its output is discarded. If the move happens after the answers, the round stays Open
until the task returns to Backlog and the analyst is asked again.
