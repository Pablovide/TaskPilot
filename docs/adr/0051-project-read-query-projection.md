# ADR 0051 - Project list uses a dedicated read projection

- Status: Proposed
- Date: 2026-10-27

## Context

The project list combines aggregate properties with counts and the caller's access role. Loading and assembling tracked aggregates would add unnecessary relationship loading and risk N+1 queries.

## Decision

Use a Domain query service and read-store port backed by one no-tracking EF projection for project cards.

## Options considered

- Load project aggregates and query counts per project: rejected because it creates avoidable queries and tracking overhead.
- Put EF queries in the controller: rejected because the API must remain thin and the Domain owns query behavior.

## Consequences

Projection fields must change alongside the project card contract. Visibility remains based on administrator role or a team granted access to the project.
