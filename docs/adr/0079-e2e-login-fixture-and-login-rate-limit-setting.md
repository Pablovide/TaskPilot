# ADR 0079 - E2E login fixture and login rate-limit setting

- Status: Accepted
- Date: 2026-11-17
- Implements: [0063](0063-e2e-smoke-against-running-stack.md), RISK R1 of task 3.1, U9 of task 3.2

## Context

`POST /auth/login` is limited to 10 requests per minute per IP. The Playwright suite logs in more than that (seeded users, users the
tests create), so it either waited on `429` or failed.

## Decision

- `docker-compose.yml` passes `RateLimiting__Login__PermitLimit` to the Api with the default `10` (unchanged for production). The CI
  `e2e` job sets it to `200` for its compose run only; `.env.example` stays production-like.
- A Playwright `globalSetup` logs in once per seeded user and stores the access tokens (15 minutes) in `web/e2e/.auth/sessions.json`.
  API specs read them with `sharedSession`; browser specs sign in through the API with `signIn` (the refresh cookie lands in the browser
  context) and only the smoke test uses the real form.
- Only access tokens are shared. A browser storage state is not: the refresh token rotates on every use and a reused one revokes the
  whole family (ADR 0056), so a shared cookie would log the next test out.
- `loginRaw` waits on `429` and retries, so the suite also passes against a stack with the default limit.

## Options considered

- Disable the limiter in the e2e environment: rejected, the limiter is part of the behaviour under test.
- Share a Playwright `storageState`: rejected, see above.

## Consequences

The suite is quick with the e2e limit and merely slower with the default one. Tokens of the seeded users live in an ignored local file.
