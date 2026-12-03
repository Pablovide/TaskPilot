# ADR 0120 - Agents API: application services for runs and refinement

- Status: Accepted
- Date: 2026-12-03
- Implements: R1, R8, R9, C5, C10-C15 of task 3.6 (`docs/orchestration/analyst-agent/contract.md`)
- Relates to: [0043](0043-refinement-answers-as-comments.md), [0044](0044-run-cancellation-and-single-active-run.md),
  [0113](0113-agent-run-lifecycle-additions.md), [0114](0114-refinement-round-rationale-and-answers.md)
- Written by the lead at integration (the WS3 worker did not write it); it records what WS3 built (0e85a0d).

## Context

Eight operations of `agents.yaml` answered 501: QueueAnalystRun, ListTaskAgentRuns, GetAgentRun, CancelAgentRun,
ListRefinementRounds, GetRefinementRound, AnswerRefinementQuestion and ConfirmRefinementScore. They must queue, read, answer,
confirm and cancel without running anything (the Worker runs the runs), with one pre-check order shared by the explicit trigger and
the automatic re-evaluation after the last answer.

## Decision

- Application services in Domain.Impl: `AgentRunCommands` / `AgentRunQueries` (`TaskPilot.Domain.Agents.Runs`) and
  `RefinementCommands` / `RefinementQueries` (`TaskPilot.Domain.Agents.Refinement`). `AnalystRunQueuer` is the single place that runs
  the pre-checks of C11 (archived project, provider configured as 409, rounds left per C10, open round answered, Backlog and not
  blocked, no active run), queues with the human actor and the budget copied from `MaxTokensPerRun`, commits and then publishes
  `RunAgentRun` with `CancellationToken.None` under a 10 s bound. A lost publish is logged (`IAgentRunLog.Warning`) and recovered by
  the sweeper; the response is still 202.
- The single-active-run race is decided by the filtered unique index: a `PreconditionFailed` from the save maps to 409
  `Agents.RunAlreadyActive` (C13).
- `AnswerRefinementQuestion` commits the human comment and its link first, then, when no question of the round is left unanswered,
  runs `AnalystRunQueuer` in a second unit of work; `RefinementAnswerResult` reports `reevaluationQueued` and, when false, the error
  code (C15). A failed pre-check never rolls the answer back.
- The availability of the analyst (`RefinementRoundList.analyst`, C14) is computed by the same pre-check code, so the UI's disabled
  reason and the queue's 409 cannot disagree.
- `CancelAgentRun` calls `RequestCancellation`; a Queued run is Cancelled at once, a Running run is cancelled by the Worker's watcher
  (C5); a terminal run is 409 `Agents.RunNotActive`.
- Every operation resolves the task (directly or through the round or run) with `ProjectAccessGuard`: no access is 404; the eight
  operations are listed in `ProjectAccessCoverage` and in the authorization parity fixtures.
- Domain.Impl logs through the `IAgentRunLog` port (lead M2): no logging package is referenced by the domain.

## Consequences

- The Api never resolves the LLM client: queueing works with the provider down, and the run fails in the Worker with a fixed reason.
- `AnalystOptions.MaxRounds` must be equal in the Api (bound by `AddAnalystApiOptions`) and the Worker (`AddAgentWorker`); both read
  `Agents:Analyst`.
- Multi-instance Api is safe for the race (the index decides); the publish-after-commit gap is closed by the sweeper.
