# ADR 0138 - Manual agent retries: run trigger, round caps, supersede and block author

- Status: Accepted
- Date: 2026-12-07

## Context

A human had no way to run an agent again after the analyst used its rounds, or after a pipeline run failed, short of reassigning.

## Decision

- `AgentRun` records `AgentRunTrigger` (`Normal`, `Retry`) and `RetryOf`. A pipeline retry must name the run it retries; a normal run
  must not; an analyst retry may name none. A violation answers `Agents.RunNotRetryable`. A retry run produces the activity
  `AgentRunRetried` (type 20) instead of `AgentRunQueued` / `AgentHandover`.
- Analyst retry reuses `QueueAnalystRun` with an optional `{ "mode": "retry" }`; no new operation.
- `MaxRounds` limits only the automatic chain (since the latest round opened by a retry); `MaxManualRounds` (10, `>= MaxRounds`,
  at most 50) limits all rounds of a task. `RefinementRound.Create` receives both counts and `startedByRetry`, which it stores so the
  chain is computable from the rounds alone.
- `RefinementRound.Supersede(now)` closes an Open round as `NeedsAnotherRound` with `SupersededAt`; no event.
- `BlockReason.SetByAgent` records who blocked; a pipeline retry may clear only an agent-set block. Existing blocks read as
  human-set, the safe direction. The column is NULL when the task is not blocked, because EF maps the block as an optional complex
  type; the migration must set 0 on existing blocked rows.
- Pipeline retry is the new `RetryAgentRun` operation (202, no `If-Match`): a fresh run, never a resume.
- `AgentRun.FailureDetail` (sanitized, at most 500) is added now so the pipeline can store what the run panel shows.

## Options considered

- A separate `RetryAnalystRun` operation: rejected, same resource and pre-checks.
- Resume the old pipeline run: rejected, terminal states are final (ADR 0014).

## Consequences

One migration adds `Trigger`, `RetryOf`, `FailureDetail`, `SupersededAt`, `StartedByRetry` and `BlockedByAgent`.
