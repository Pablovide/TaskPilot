# ADR 0006 - Plural aggregate namespaces and shared value objects

- Status: Accepted
- Date: 2026-10-20

## Context

A namespace and aggregate with the same simple name cause ambiguous or confusing references. Shared value objects are needed across modules without module dependencies. (A-1, A-3, A-4, A-5)

## Decision

Pluralise aggregate namespaces (Users, Teams, Projects, TaskItems, Refinement, Runs, etc.) and place shared VOs in Common.

## Options considered

- Keep the decision implicit in implementation: rejected because it makes architecture rationale hard to review and preserve.
- Use the alternative noted in the context (separate Application layer, provider SDK contract, arbitrary configuration identity, or unrestricted repository access): rejected because it conflicts with the stated decisions or creates avoidable coupling.

## Consequences

The architecture has explicit, reviewable boundaries. The concrete adapters and host wiring remain implementation work assigned to later workstreams; this ADR records the contract and does not claim those adapters are complete.
