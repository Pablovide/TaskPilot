# ADR 0018 - Cross-aggregate reactions use domain events and in-process handlers

- Status: Accepted
- Date: 2026-10-20

## Context

Agent runs, tasks and refinement rounds must react to each other (run started -> task Doing, task blocked -> run cancelled, ...) without aggregates referencing each other.

## Decision

Aggregates raise domain events; in the same unit of work in-process handlers write the `ActivityEntry` and call follow-up commands (see `task-status.md`). Only long-running agent work goes to RabbitMQ. A follow-up command that fails for a business reason (`InvalidTransition`, `Blocked`, `AlreadyBlocked`) is logged and treated as a no-op, never rolled back.

## Options considered

- Aggregates call each other: rejected, breaks aggregate boundaries (D1).
- Everything through RabbitMQ: rejected, eventual consistency and extra failure modes for instant, cheap reactions.
- Orchestrator service owning a saga: rejected, heavy for six rules.

## Consequences

`EfUnitOfWork` calls `IDomainEventDispatcher` before events are cleared (implemented; `NoOpDomainEventDispatcher` until handlers exist). Handlers must be idempotent.
