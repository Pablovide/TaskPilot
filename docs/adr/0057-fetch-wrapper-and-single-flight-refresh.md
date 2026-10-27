# ADR 0057 - Fetch wrapper and single-flight refresh

- Status: Proposed
- Date: 2026-10-27

## Context
Refresh tokens rotate on every use, and presenting a revoked one revokes all of the user's tokens (ADR 0032). Parallel 401s
that each refresh would trigger that revocation.

## Decision
One wrapper (`web/src/lib/api/client.ts`) sends base `/api/v1`, `Authorization: Bearer`, `X-Requested-With: TaskPilot`,
`credentials: same-origin`, parses ProblemDetails into `ApiError { status, code, title }`. On 401 it awaits one shared
RefreshSession promise, retries once, else clears the token and navigates to `/login`. The browser only talks to the web
origin; Next rewrites `/api/:path*` to `API_INTERNAL_URL`.

## Options considered
- Per-request refresh: rejected, breaks rotation under concurrency.
- Axios/ky: rejected, D10 forbids new packages.

## Consequences
The redirect is a full navigation, which also resets all client state.
