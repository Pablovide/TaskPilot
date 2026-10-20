# ADR 0029 - Publish agent work after commit

- Status: Accepted
- Date: 2026-10-20

## Context
An agent message must refer to durable, committed run state.

## Decision
Publish integration messages only after the database commit succeeds. Recover a lost publish via the Queued-run sweep.

## Options considered
- Publish before commit: rejected because it exposes rolled-back work.
- Transactional outbox: recorded alternative; rejected for this scope in favor of sweep recovery (ADR 0026).

## Consequences
The unit-of-work integration must separate transaction commit from external publish and tolerate retry/duplicate delivery. `EfUnitOfWork` never publishes; the caller does, after `SaveChangesAsync`. Runs queued inside event handlers are published by the sweep until task 2.7 chooses an after-commit hook (see messaging.md).
