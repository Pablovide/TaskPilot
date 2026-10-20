# ADR 0005 - Result pattern and DomainError

- Status: Accepted
- Date: 2026-10-20

## Context

Expected domain rule failures are part of command outcomes. Exceptions obscure those ordinary outcomes and should not be used for validation failures.

## Decision

Return Result / Result<T> with DomainError values from domain operations. Reserve exceptions for exceptional programming or runtime conditions.

## Options considered

- Exceptions for business-rule failures: rejected because invalid transitions and validation are expected outcomes; exceptions hide them from signatures and make the Api map them by type.
- Return `bool` or null: rejected because loses the reason the Api needs to produce a precise error response.

## Consequences

Every command returns `Result` / `Result<T>` and the Api maps `DomainError` codes to HTTP responses. Exceptions remain for programming errors (null arguments, unknown enum values) and infrastructure faults. Callers must check results; an ignored result is a silent failure.
