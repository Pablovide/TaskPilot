# ADR 0010 - Typed escalation on AgentRun

- Status: Accepted
- Date: 2026-10-20

## Context
`Escalate(reason, now)` stored only free text. Downstream handlers (D5) must tell "missing context" from every other cause
to pick `EscalateForMissingContext` or `FlagBlocked`, and parsing text for that is fragile.

## Decision
Add enum `EscalationKind { MissingContext, Blocked, ReviewLoopLimit, TestLoopLimit, StageLimit, TokenBudget }`. The run stores
`EscalationKind?` (column `EscalationKind` tinyint NULL with a CHECK), `Escalate(kind, reason, now)` replaces the old
signature, and `AgentRunStatusChanged` carries `EscalationKind?`. The aggregate picks the kind for Blocked stages, loop caps,
the stage cap and the token budget.

## Options considered
- Keep the string and match on it: rejected, brittle and untestable.
- Derive the kind from `FailureReason` prefix: rejected for the same reason.
- Separate event per cause: rejected, multiplies events for one transition.

## Consequences
Handlers switch on the kind. Adds one nullable column. All callers of `Escalate` changed (only tests existed).
