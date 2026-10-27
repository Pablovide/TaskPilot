# ADR 0052 - Board query composes fixed columns and ordered cards

- Status: Proposed
- Date: 2026-10-27

## Context

The board contract requires all five columns in a fixed order, including empty columns, while cards are ordered by fractional position.

## Decision

The board query returns the project header and a flat read projection of tasks; the Domain query service composes Backlog, ToDo, Doing, Review, Done columns and sorts cards by position then task number.

## Options considered

- Let the client infer missing columns: rejected because empty columns are part of the response contract.
- Sort only in the database: rejected because fixed empty-column composition is application behavior and needs a deterministic tie-breaker.

## Consequences

The board is a single unpaginated query result. The tie-breaker is task number when positions match.
