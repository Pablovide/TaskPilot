# ADR 0011 - Token budget exhaustion escalates the run

- Status: Accepted
- Date: 2026-10-20

## Context
`AddUsage`/`RecordStage` rejected usage over the budget but left the run Running, so nothing guaranteed the caller moved it on.

## Decision
Inside the aggregate, usage or a stage that would exceed `TokenBudget` escalates the run with `EscalationKind.TokenBudget`
(reason "The run would exceed its token budget."). The offending usage or stage is not recorded. The method still returns
`Failure(AgentErrors.TokenBudgetExceeded)` so the caller can log it. `AddUsage` now takes `now` for the event timestamp.
Other validation (wrong stage, not running) is checked first and never escalates.

## Options considered
- Leave it to the caller to fail the run: rejected, a run could stay Running with no way forward.
- Record the stage then escalate: rejected, the budget would be exceeded in the stored totals.
- Fail instead of escalate: rejected, a human can raise the budget and retry, which is what escalation means.

## Consequences
A failed result may come with a state change; callers must not retry the call. `AddUsage` signature changed (no non-test callers yet).
