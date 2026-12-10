# ADR 0147 - Provider-reported cost

- Status: Accepted
- Date: 2026-12-08

## Context

The CLI reports `total_cost_usd`, its own client-side estimate, per call (contract C4, A3). `ILlmPricing` only estimates
from tokens, and activity is written once per run, after the calls are gone.

## Decision

- `LlmCompletion<T>` and `LlmFailure` carry an optional `ReportedCostUsd`; money spent on a failed attempt is kept, like
  its tokens.
- `AgentRun.ReportedCostUsd` accumulates it through `AddUsage`; it stays null until a call reports a cost. A negative
  value is dropped and the sum is capped at the `decimal(18,6)` maximum.
- `AgentRunFinishedActivityHandler` uses the run's reported cost when present, else 0 for Ollama, else `ILlmPricing`.
- The figure is an estimate. With a subscription token it is not an invoice.

## Options considered

- A new `ILlmPricing` signature taking a completion: rejected, its only caller has a finished run, not a completion.
- Price the CLI from a table: rejected, the CLI already knows the model and the cache discounts.

## Consequences

A migration adds `AgentRuns.ReportedCostUsd`. This is plumbing only: agent behaviour does not change, and the token budget
still works from tokens.
