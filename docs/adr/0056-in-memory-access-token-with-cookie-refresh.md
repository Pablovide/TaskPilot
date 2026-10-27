# ADR 0056 - In-memory access token with cookie refresh

- Status: Proposed
- Date: 2026-10-27

## Context
ADR 0032 defines the `tp_refresh` HttpOnly cookie and the JWT access token. The web app must hold the access token somewhere.

## Decision
The access token lives in a module variable (`web/src/lib/api/token.ts`) only: never localStorage, sessionStorage or a
JS-readable cookie. On every page load `AuthProvider` calls RefreshSession to obtain a token and the user. Next `proxy.ts`
(Next 16 name for middleware) redirects to `/login` when the `tp_refresh` cookie is absent, and `/login` to `/projects` when
present; it only checks presence, the client handles expiry.

## Options considered
- localStorage token: rejected, readable by any script (XSS).
- Server-side session in Next: rejected, adds a second session model next to the Api's.

## Consequences
A reload costs one refresh round trip and rotates the refresh token. A stale cookie shows a brief loading state, then `/login`.
