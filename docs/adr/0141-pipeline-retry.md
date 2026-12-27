# ADR 0141 - Pipeline retry: fresh run, block author rule, ReturnToDoingOnRetry

- Status: Accepted (amended by [0168](0168-agent-delivery-lifecycle-and-recovery.md): with agent push on, a retry is refused on the default branch, during a delivery and until its commit is synced)
- Date: 2026-12-07
- Implements: C10 of the post-3.8 fixes
- Relates to: [0014](0014-agent-run-final-state-machine.md), [0138](0138-manual-agent-retries.md)

## Context

After an escalated or failed pipeline run the task stayed blocked and the human had no way to try again.

## Decision

- `RetryAgentRun` queues a fresh pipeline run (`Trigger = Retry`, `RetryOf`) for the latest run of the task, of any kind,
  when that run is a Failed, Escalated or Cancelled pipeline run and the task is still the agent's.
- Only a block set by the agent is cleared. A block set by a human answers `Tasks.Blocked`.
- An optional instruction (at most 4000 characters) becomes a human summary `Retry instruction: ...`, so it reaches the
  prompts as ordinary delimited task data.
- The checks, the block removal, the summary and the queued run are one unit of work; the message is published after commit.
- `ReturnToDoingOnRetry` moves a task in Review to Doing when the retry run is queued; ToDo is handled by the existing rules.

## Options considered

- Resume the old run: rejected, terminal states are final.
- Clear any block: rejected, it would override a human decision.

## Consequences

Each retry costs a full run, planner included.
