# ADR 0006 - Plural aggregate namespaces and shared value objects

- Status: Accepted
- Date: 2026-10-20

## Context

A namespace and aggregate with the same simple name cause ambiguous or confusing references. Shared value objects are needed across modules without module dependencies. (A-1, A-3, A-4, A-5)

## Decision

Pluralise aggregate namespaces (Users, Teams, Projects, TaskItems, Refinement, Runs, etc.) and place shared VOs in Common.

## Options considered

- Singular namespaces (`User`, `Task`): rejected because clash with the type names and with `System.Threading.Tasks`.
- Value objects duplicated per aggregate: rejected because `Score`, `BranchName` and ids are used by several modules (A-3, A-4); copies drift.

## Consequences

Namespaces read `TaskPilot.Domain.Tasks.TaskItems`. Shared value objects and ids live in `Common` and are referenced by all modules, so `Tasks` does not depend on the `Projects` folder.
