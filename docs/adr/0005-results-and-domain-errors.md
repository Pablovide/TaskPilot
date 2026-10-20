# ADR 0005 - Result pattern and DomainError

- Status: Accepted
- Date: 2026-10-20

## Context

Expected domain rule failures are part of command outcomes. Exceptions obscure those ordinary outcomes and should not be used for validation failures.

## Decision

Return Result / Result<T> with DomainError values from domain operations. Reserve exceptions for exceptional programming or runtime conditions.

## Options considered

- Keep the decision implicit in implementation: rejected because it makes architecture rationale hard to review and preserve.
- Use the alternative noted in the context (separate Application layer, provider SDK contract, arbitrary configuration identity, or unrestricted repository access): rejected because it conflicts with the stated decisions or creates avoidable coupling.

## Consequences

The architecture has explicit, reviewable boundaries. The concrete adapters and host wiring remain implementation work assigned to later workstreams; this ADR records the contract and does not claim those adapters are complete.
