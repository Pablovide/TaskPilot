# ADR 0027 - Idempotent agent run consumer

- Status: Accepted
- Date: 2026-10-20

## Context
At-least-once delivery causes duplicate and stale messages.

## Decision
Treat the AgentRun row as source of truth. Ignore terminal runs; Start Queued runs; InterruptThenStart Running runs; dead-letter
invalid or exhausted attempts. Keep the decision as a pure Domain policy with attempt values supplied by the caller.

## Options considered
- Deduplication table: rejected because it duplicates authoritative lifecycle state.
- Message payload as state: rejected because messages may be stale or duplicated.

## Consequences
Consumers reload the run before acting and must persist lifecycle transitions before acknowledging.
