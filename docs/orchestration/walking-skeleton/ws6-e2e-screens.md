# WS6 - E2E smoke and screenshots (agent: Claude Code)

Branch `feat/walking-skeleton-ws6` from `feat/walking-skeleton` AFTER WS1-WS5 are integrated (the lead says so in the dispatch).
First read `docs/orchestration/walking-skeleton/contract.md` fully (autonomy, D1-D11, A1-A7, shared rules, especially D11).

## You OWN (exclusive)

`web/e2e/**`, `web/playwright.config.ts`, `docs/orchestration/walking-skeleton/screens/**`, ADRs 0063-0065 (suggested: e2e against the
compose stack; screenshot-as-review-artifact policy; test data via the demo seed), `docs/orchestration/walking-skeleton/ws6-report.md`.
No edits to `web/package.json` (add the scripts request to your report; the lead adds `"e2e": "playwright test"` before you start).

## Work

1. `playwright.config.ts`: `baseURL` from `BASE_URL` (default `http://localhost:3000`), Chromium only, viewport 1440x900, trace on
   first retry, HTML reporter to `web/playwright-report`, retries 1 on CI, no `webServer` (the stack is started by compose).
   Add `playwright-report/` and `test-results/` to `web/.gitignore` if missing (you may touch that file).
2. `web/e2e/smoke.spec.ts` (D11), credentials from `E2E_ADMIN_EMAIL` / `E2E_ADMIN_PASSWORD` with the `.env.example` defaults:
   login with the bootstrap admin -> `/projects` lists the seeded projects (names from the demo seed in WS1's
   `Seeding`) -> open one board -> five columns with the expected headings and at least one card per seeded column, one Agent card
   and one Blocked card visible -> assignee filter works (AI Agent narrows) -> logout -> visiting `/projects` redirects to `/login`.
   Also: wrong password shows an error; no token in `localStorage`/`sessionStorage` (assert); `tp_refresh` cookie is HttpOnly.
   Use role/label locators only (no CSS selectors) to enforce accessibility.
3. Screenshots: a separate test (`screens.spec.ts`) saves `login.png`, `projects.png`, `board.png` (full viewport 1440x900) into
   `docs/orchestration/walking-skeleton/screens/` (path via `SCREENSHOT_DIR` env, default that folder, resolved from the repo root).
4. You cannot run the compose stack (Docker daemon absent). If a SQL Server is reachable (LocalDB / local instance) you may run the
   Api (`dotnet run`, env from `.env.example`) and `next dev`/`next start` and run the specs against them; if not, run the specs in
   "list" mode (`npx playwright test --list`) and `tsc` for type validity, mark the execution NOT RUN with the reason, and leave
   `screens/` with a README stating that screenshots are produced by the first CI/compose run.
5. `npm run lint` / `typecheck` must pass including `e2e/`.

## Acceptance

`npx playwright test --list` shows the specs; lint/typecheck/build pass; either a green local run with screenshots committed, or an
honest NOT RUN with the exact blocker.
