# ADR 0014 - Final AgentRun state machine

- Status: Accepted
- Date: 2026-10-20

## Context
After ADRs 0010-0013 the transitions of the aggregate needed one definitive statement.

## Decision
Queued -> Running | Cancelled. Running -> Succeeded | Failed | Escalated | Cancelled | Queued (Interrupt). Succeeded, Failed,
Escalated and Cancelled are final: every command from them returns `AgentErrors.InvalidTransition` and raises no event.
Escalated is not resumable; a human re-queues a new run. Diagram and tables: `docs/architecture/state-machines/agent-run.md`.

## Options considered
- Resume Escalated runs in place: rejected, the loop counters and budget that caused it would need resetting rules.
- Allow Queued -> Failed: rejected, a queued run that cannot start is Cancelled by a human (the sweep only re-publishes it).

## Consequences
Retrying after escalation creates a new AgentRun (new budget, new counters). The machine is covered by unit tests for every
legal and illegal transition.
