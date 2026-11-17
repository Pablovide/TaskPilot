# ADR 0072 - Authorization levels and the parity test

- Status: Accepted
- Date: 2026-11-17
- Implements: [0033](0033-404-over-403-for-inaccessible-resources.md) (404 vs 403), task 3.2 U3

## Context

The contract declares an `x-authz` level on every operation, but nothing tied it to the controllers: a new action without its
`[Authorize]` attribute, or an implemented ProjectAccess operation that skips the project check, would compile and ship.

## Decision

- Exactly four levels, mapped 1:1 to `x-authz`: `Anonymous` = `[AllowAnonymous]`; `Authenticated` = the fallback policy (no attribute);
  `Administrator` = `[Authorize(Policy = AuthPolicies.AdminOnly)]` on the action; `ProjectAccess` = authenticated plus the per-project
  check of the application service (ADR 0074).
- A member calling an Administrator action gets 403 problem+json `Auth.AdminRequired` (`ProblemAuthorizationResultHandler`; the lead
  prompt's `Auth.Forbidden` is the same condition, B1). A resource the caller cannot see is 404 with the resource's code, never 403.
- `AuthorizationParityTests` (Api.Tests) reads `Fixtures/openapi.bundled.json` (JSON bundle of docs/api, regenerated whenever the
  contract changes), matches every operationId to its controller action by route `Name` (64 of 64), and asserts the effective level
  (action and controller attributes, `AllowAnonymous` wins) equals `x-authz`. Every ProjectAccess operation must be in
  `ProjectAccessCoverage.Operations` (Domain.Impl) or in the test's explicit "pending" list with the owning task; a pending action
  that is no longer a 501 stub fails the test, so implementing it forces moving it to the covered list.

## Options considered

- Policy per level via a custom `IAuthorizationRequirement` for ProjectAccess: rejected, the check needs the project id, which is
  resolved inside the service from the aggregate (task id to project).
- Generate the attributes from the contract: rejected, a reflection test is simpler and catches drift in both directions.

## Consequences

A new operation cannot reach CI without a matching level; the fixture must be re-bundled with the contract. Residual risk of
revocation lag is in [0073](0073-refresh-token-revocation-on-role-and-password-change.md).
