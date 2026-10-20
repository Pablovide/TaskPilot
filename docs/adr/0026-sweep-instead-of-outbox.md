# ADR 0026 - Sweep instead of outbox

- Status: Accepted
- Date: 2026-10-20

## Context
Publishing after database commit can lose a notification if the process exits between commit and publish.

## Decision
Use startup and periodic sweeps to republish old Queued rows and interrupt Running rows without a fresh heartbeat. Do not add an
outbox table for this design.

## Options considered
- Transactional outbox: rejected for this scope because it adds schema, relay lifecycle, and delivery state; the run row already
  provides a recoverable source of truth and bounded sweep delay.
- Publish before commit: rejected because consumers could observe a run whose transaction later rolls back.

## Consequences
Recovery is eventually consistent and depends on sweep cadence. The heartbeat field, the stale-run repository query and the `(Status, QueuedAt)` index it needs are not built yet; they are designed in messaging.md and delivered with the sweep in task 2.7.
