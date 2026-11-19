# ADR 0073 - Refresh-token revocation on role and password change

- Status: Accepted
- Date: 2026-11-17
- Implements: [0046](0046-jwt-hs256-access-token-and-configuration-keys.md), [0056](0056-in-memory-access-token-with-cookie-refresh.md), task 3.2 U4

## Context

The access token carries the role claim and lives 15 minutes; sessions are renewed with a rotating refresh token. A role or password
change had no effect on existing sessions, so a demoted user could refresh into a new token for the next 7 days (the new token would
carry the new role, but the old session and a stolen refresh token survived a password change).

## Decision

- `User.ChangeRole(newRole, activeAdminCount, now)` revokes every refresh token when the role really changes (same role: no-op, no
  revocation; LastAdmin refusal: nothing changes). `User.ChangePassword(newHash, now)` revokes every refresh token. `Deactivate` already
  revoked; `Reactivate` does not restore sessions. `AuthService.RefreshAsync` refuses inactive users (`Identity.UserInactive`) and
  revoked tokens (`Identity.TokenRevoked`), both 401.
- No per-request user lookup (Pablo's decision): the API still trusts a valid access token.
- **Accepted residual risk:** a deactivated or demoted user keeps the rights of the access token they already hold for up to 15 minutes
  (the token lifetime). A password change does not invalidate the current access token either. Rejected alternative: checking the user
  (role, active flag) in the database on every request, which would add a query to each call and remove the stateless token benefit.
- `ChangeMyPassword` (WS1) revokes every session including the current one and clears the `tp_refresh` cookie; the web signs out.

## Consequences

Effects on refresh are immediate; effects on already-issued access tokens end within 15 minutes. Project access is not part of this
window: it is evaluated per request from the database (ADR 0074).
