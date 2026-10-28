# ADR 0063 - E2E smoke runs against an externally started stack

- Status: Proposed
- Date: 2026-10-28

## Context

The walking skeleton spans web, Api, SQL Server and RabbitMQ. Only a browser-level test exercises the cookie, rewrite and proxy interplay.

## Decision

Playwright (Chromium only, 1440x900) lives in `web/e2e/` and targets `BASE_URL` (default `http://localhost:3000`). There is no `webServer`: the stack is started by compose in CI, or by a local Api plus `next start`. Specs use role and label locators only. Credentials come from `E2E_ADMIN_EMAIL` / `E2E_ADMIN_PASSWORD`, defaulting to the `.env.example` values.

## Options considered

- Playwright `webServer` starting the apps: rejected, it would hide the compose wiring the test exists to verify.
- Mocked API: rejected, it cannot catch contract or cookie-scope defects (the first local run found two).

## Consequences

The suite needs a running, seeded stack. It also asserts session hygiene: no token in web storage, `tp_refresh` is HttpOnly and SameSite=Strict.
