# ADR 0032 - Refresh token transport: httpOnly cookie

- Status: Proposed
- Date: 2026-10-22

## Context
Sessions use a short-lived JWT access token and a rotating refresh token (`User.IssueRefreshToken`, `RotateRefreshToken`). The refresh token must reach the client without being readable by page scripts. Decision R3, awaiting confirmation by Pablo.

## Decision
Return the access token in the JSON body and the refresh token only in an httpOnly, Secure, SameSite=Strict cookie `tp_refresh` with `Path=/api/v1/auth`. Rotate it on every refresh; presenting a revoked token revokes all tokens of the user. Auth endpoints that use the cookie also require `X-Requested-With: TaskPilot`. Logout needs only the cookie and revokes all sessions because the domain has no single-token revocation.

## Options considered
- Refresh token in the response body, kept in `localStorage`: rejected because any XSS reads it.
- Refresh token in the body, kept in memory only: rejected because a page reload would force a login.
- Cookie without a path restriction: rejected because it would be sent with every API call for no benefit.

## Consequences
Web and Api must share a site (same origin through the dev proxy and in production) because of SameSite=Strict. Non-browser clients must handle cookies. Cookie handling needs CORS with credentials only if the origins ever differ. If rejected, the contract changes to a body field and a request header and the cookie scheme is removed.
