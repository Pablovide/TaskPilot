# WS4 report - E2E and login fixture (task 3.2)

Branch: `Pablovide/feat-users-rbac-ws4` (from the integrated base 283ea46). Not pushed.

## Summary

API E2E (`api-admin.spec.ts`, 14 tests) and UI E2E (`admin.spec.ts`, 4 tests) of U11, plus the login hardening of U9: a Playwright
global setup with shared access tokens, the compose passthrough of `RateLimiting__Login__PermitLimit`, the CI e2e setting, and the
local e2e instructions. The whole suite (31 tests) passes against the running stack. All contract checks held; the only
discrepancies are documentation ones (see "Findings").

## Files

- `web/e2e/api-admin.spec.ts`, `web/e2e/admin.spec.ts`, `web/e2e/global-setup.ts` (new)
- `web/e2e/support.ts` (shared sessions, refresh-cookie helpers, `loginRaw` with 429 retry, `signIn` via API, `signInViaForm`,
  `submitLoginForm` with 429 retry), `web/e2e/smoke.spec.ts` and `api-kanban.spec.ts` (moved onto the shared helpers; assertions unchanged)
- `web/playwright.config.ts` (`globalSetup`, `timeout: 150_000`), `web/.gitignore` (`e2e/.auth/`; not in the owned list, one line, needed so tokens are never committed)
- `docker-compose.yml` (`api.environment`), `.github/workflows/ci.yml` (e2e job), `docs/dev/running-locally.md`
- `docs/adr/0079-e2e-login-fixture-and-login-rate-limit-setting.md`, `docs/orchestration/users-rbac/screens/*.png` (admin-users, admin-teams, admin-projects, change-password-dialog at 1440x900), this report

## Decisions implemented

U9 (global setup, compose passthrough default 10, CI value 200, `.env.example` untouched), B7, B9 (ADR 0079), U11 (all listed scenarios), B1 (codes asserted: `Auth.AdminRequired`, `Identity.CurrentPasswordIncorrect`, `Identity.PasswordPolicy`, `Identity.EmailTaken`, `Identity.TeamNameTaken`, `Projects.KeyTaken`, `Identity.LastAdmin`, `Identity.MemberAlreadyInTeam`, `Identity.MemberNotInTeam`, `Identity.UserNotFound`, `Projects.AccessAlreadyGranted`).

## Tests added

- `api-admin.spec.ts`: 14 - member 403 on 8 admin operations; created user 403; 401 without token; grant -> project in list + board 200 -> revoke 404; remove member -> 404 (and `MemberNotInTeam`); team visibility (member sees own teams only, GetTeam of another 404); role change to Admin (old refresh 401, re-login and refresh carry admin); demote kills old refresh; deactivate (refresh 401, login 401, reactivate does not restore sessions); LastAdmin 409 (demote and deactivate); ChangeMyPassword (wrong 400, weak 400, 204, cookie cleared, old refresh 401, old password 401, new password works); duplicate email/team/key 409; duplicate member/unknown user/duplicate grant; validation problem+json.
- `admin.spec.ts`: 4 - create user + team + project and grant through the UI, member then sees the project and has no admin entry or "+ New project"; member `/admin` shows "Page not found"; change password through the dialog (wrong current inline error, success -> `/login?notice=password-changed` with the notice); screenshots.
- Existing 13 tests (smoke 4, screens 1, api-kanban 8) keep their assertions; suite total 31 (13 + 18).

## Verification

From `web/`:

| Command | Result |
|---|---|
| `npm run lint` | pass |
| `npm run typecheck` | pass |
| CI YAML (`js-yaml` parse) / `docker compose config -q` | parse OK |
| `npx playwright test`, run 1 (Api with `RateLimiting__Login__PermitLimit=200`, not restarted between runs) | `31 passed (15.5s)` |
| `npx playwright test`, run 2 (same Api) | `31 passed (13.7s)` |
| `npx playwright test`, default limit 10, run 1 (Api restored to the default, not restarted between) | `31 passed (2.3m)` |
| `npx playwright test`, default limit 10, run 2 | `31 passed (3.2m)` |

Backend commands NOT RUN (no `src/` change).

The Api was recreated twice (permitted once for the passthrough check; the second recreate restored the default):
`docker compose -p taskpilot --env-file <main checkout .env> up -d --wait --no-build --no-deps api` from this worktree, first with
`RateLimiting__Login__PermitLimit=200` (confirmed in `docker inspect`: passthrough works), then without it (`=10`). The stack now runs with the default limit.
An earlier pair of runs at the default limit failed in run 2 (screens/smoke timed out on 429 waits before `timeout: 150_000` and the form retry
existed); fixed in `support.ts` and the config, not by weakening assertions.

## DECISION items

- D1: `signIn` logs in through the API (`page.request` shares the browser cookie jar) instead of the form; only the smoke test uses the form (`signInViaForm`). Rejected: Playwright `storageState` (refresh rotation: a reused token revokes the family, ADR 0079).
- D2: shared sessions carry access tokens only (`e2e/.auth/sessions.json`, ignored); a token expiring within 2 minutes triggers a real login.
- D3: the contract's "role change -> after refresh the new access token has admin rights" cannot hold literally, because U4 revokes every refresh token on a role change. Asserted U4: old refresh 401; the user signs in again (role Admin) and the refresh of that new login returns an admin token.
- D4: LastAdmin runs on the seeded admin only when `ListUsers` shows exactly one active administrator (other tests demote the admins they create, and a `beforeAll` sweep demotes leftover `e2e.*` admins); otherwise it is skipped with a reason. If the Api wrongly allowed the change, the still-valid admin token restores the seeded admin before the test fails. It ran (not skipped) in every recorded run.
- D5: 404 code for an inaccessible project board is `Projects.NotFound` (runtime), for an inaccessible team `Common.NotFound`; see Findings.
- D6: CI step gets `E2E_MEMBER_PASSWORD: ChangeMe_Demo!Passw0rd` (the `.env.example` dev placeholder) because the global setup logs in the seeded members and CI had no way to pass it.
- D7: `timeout: 150_000` in the Playwright config so a login waiting on the default 429 window does not fail a test.
- D8: e2e data (users, teams, projects named `e2e ...`/`UI ...`) accumulates; there is no delete operation. The screenshots therefore show leftover rows.

## Findings (API/UI vs contract)

No functional failures. Documentation discrepancies:

- `GetBoard` for an inaccessible project answers `Projects.NotFound`; `tasks.yaml` says "no domain code" and the conventions table lists `Common.NotFound` for "missing aggregate or no project access" (the same table row 96/114). `GetTeam` of a foreign team answers `Common.NotFound`. The two differ by resource; the docs should state the code per resource.
- `docs/api/modules/identity.yaml` `ChangeMyPassword` description still says the domain keeps refresh tokens valid after a password change (a stale DECISION); runtime (U4) revokes them, and the test asserts the runtime. Docs are lead-owned.
- A failed (401) login also consumes a rate-limit permit (by design), so negative login tests count toward the 10 per minute.

## Requests for changes outside owned files

- Lead: update the `ChangeMyPassword` description in `docs/api/modules/identity.yaml` (stale DECISION) and state the 404 code per resource in conventions.
- Lead: `docs/adr/README.md` row for ADR 0079.
- Lead: `web/.gitignore` got `e2e/.auth/` (one line).
