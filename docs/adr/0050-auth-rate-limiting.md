# ADR 0050 - Rate limiting of the authentication endpoints

- Status: Proposed
- Date: 2026-10-27

## Context
Login accepts a password and must resist guessing. The contract allows 429 with `Retry-After` on any operation.

## Decision
The built-in ASP.NET Core rate limiter applies a fixed window per client IP address. Login: 10 requests per 60 seconds (`RateLimiting__Login__PermitLimit`, `RateLimiting__Login__WindowSeconds`). RefreshSession and Logout share a wider policy, 60 per 60 seconds (`RateLimiting__Refresh__*`), because the web app refreshes on every page load. A rejection is 429 `Http.TooManyRequests` as ProblemDetails with a `Retry-After` header and no queueing.

## Options considered
- Partition by email as well (the identity module mentions per IP and per email): deferred; a per-email counter needs shared state and a lockout rule that can be abused to lock out a victim.
- A distributed limiter: rejected; one Api instance.

## Consequences
Behind the Next.js rewrite and the container network every browser reaches the Api from the web container's address, so the limit is shared by all users of one deployment until forwarded headers are trusted; the limits are configuration for that reason. The counters are in memory and reset on restart.
