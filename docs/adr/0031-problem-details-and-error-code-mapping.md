# ADR 0031 - Problem Details and error code mapping

- Status: Accepted
- Date: 2026-10-22

## Context
ADR 0005 makes domain failures `DomainError` values with a stable `Code` and an `ErrorType` (Failure, Validation, NotFound, Conflict, Forbidden). The Api needs one error body and one mapping to HTTP. Decision R2.

## Decision
Every 4xx/5xx is `application/problem+json` (RFC 9457) with extensions `code` (the `DomainError.Code`), `traceId` and, for validation, `errors`. Mapping by `ErrorType`: Validation 400, NotFound 404, Conflict 409, Forbidden 403, Failure 500. Statuses with no domain kind come from Api middleware: 401, 412, 413, 415, 428, 429. A few codes override their kind (refresh-token failures and `Identity.UserInactive` on login are 401). The full table is in `docs/api/conventions.md`.

## Options considered
- Custom error envelope: rejected because RFC 9457 is a standard with library support and tooling.
- Map by exception type: rejected by ADR 0005; failures are results.
- Add `Unauthenticated`, `Concurrency` kinds to `ErrorType` now: deferred; recorded as a request to the lead because it changes domain code.

## Consequences
Clients branch on `code`. Adding a domain error needs no Api change unless it overrides its kind. The 401/412/428/429 codes are owned by the Api layer and documented in the contract.
