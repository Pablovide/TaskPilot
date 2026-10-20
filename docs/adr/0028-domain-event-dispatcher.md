# ADR 0028 - Domain event dispatcher in unit of work

- Status: Accepted
- Date: 2026-10-20

## Context
Aggregate changes require in-process choreography, while Domain must remain independent of EF and broker clients.

## Decision
Define `IDomainEventDispatcher` and `IDomainEventHandler<TDomainEvent>` in Domain. The unit of work dispatches collected events
before clearing them; handlers execute in-process and may contribute changes to the same commit.

## Options considered
- Broker domain events: rejected because synchronous same-transaction choreography would become eventual and broker-dependent.
- Aggregate-to-aggregate direct calls: rejected because it couples bounded modules.

## Consequences
Infrastructure must implement event collection/dispatch ordering and preserve events on failed persistence.
