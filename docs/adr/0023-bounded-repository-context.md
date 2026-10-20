# ADR 0023 - Bounded repository context

- Status: Accepted
- Date: 2026-10-20

## Context
Agent prompts need repository context, but unbounded retrieval can exceed model budgets.

## Decision
Use `IRepositoryContextProvider` with an explicit positive token budget on each request and report tokens used.

## Options considered
- Return an unrestricted repository snapshot: rejected because it cannot honor prompt limits.
- Couple Domain to Git APIs: rejected by D2.

## Consequences
Infrastructure retrieval must enforce the budget and return TaskPilot-owned context records.
