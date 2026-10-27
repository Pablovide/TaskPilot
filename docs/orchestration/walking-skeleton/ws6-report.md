# WS6 report - E2E smoke and screenshots

Branch `Pablovide/feat-walking-skeleton-ws6`. Nothing pushed.

## Summary

Playwright config, a smoke spec, a screenshots spec and ADRs 0063-0065 are in place. I ran the real specs against the real Api (SQL Server LocalDB scratch DB, schema from `db/init/010-schema.sql`) and `next start`: 3/3 passed and the three screenshots were produced and committed. **The run only went green after two temporary local patches to files WS6 does not own; both are real integration bugs that make the committed stack fail** (below). The patches were reverted and are saved as `ws6-integration-fixes.patch` for the lead.

## Files

`web/playwright.config.ts`, `web/.gitignore` (new: `playwright-report/`, `test-results/`), `web/e2e/support.ts`, `web/e2e/smoke.spec.ts`, `web/e2e/screens.spec.ts`, `docs/orchestration/walking-skeleton/screens/{login,projects,board}.png` + README, ADRs 0063-0065, `ws6-integration-fixes.patch`, this report.

## Decisions implemented

D11 (smoke flow, screenshots), D7 accessibility (role/label locators only). Smoke covers: wrong password error; sign in; no keys in `localStorage`/`sessionStorage`; `tp_refresh` HttpOnly + SameSite=Strict; three seeded projects; board with five columns each with a card, the Agent card and the Blocked card; filter AI Agent -> 1 card, Blocked -> 1 card, All restores; log out via user menu; `/projects` then redirects to `/login`.

## Tests added

3 Playwright tests (2 files).

## Verification

| Command | Result |
|---|---|
| `npx playwright test --list` | 3 tests listed |
| `npm run typecheck`, `npm run lint` (web) | pass, including `e2e/` |
| `npm run build` (web) | pass |
| `npx playwright test` vs local Api (LocalDB) + `next start`, **with the two patches** | 3 passed |
| Same run **without** the patches (committed code) | FAILED: login never reaches `/projects`; with only the proxy patch, the board shows "Could not load the board" |
| Compose / Docker / CI `e2e` job | NOT RUN (daemon down) |

All processes I started (Api, `next start`) were stopped and the scratch database dropped. Playwright's Chromium for 1.64.1 (build 1248) had to be downloaded locally.

## DECISION items

1. Specs live-tested only with temporary patches to others' files (not committed), because the contract forbids editing them; the patch file documents them.
2. Test data is the demo seed (ADR 0065); screenshots are review artifacts, not baselines (ADR 0064).
3. Single worker, `retries: 1` only on CI, HTML reporter plus list.
4. Project link is located as the link containing the level-2 heading, because the sidebar has a same-named link.
5. Logout trigger is located by role `button` with name `/admin/i` (its accessible name is "Administrator Administrator Admin").

## Requests for changes outside owned files

1. **WS4 `web/src/proxy.ts` vs WS1 cookie scope (blocker for the real stack).** `tp_refresh` has `Path=/api/v1/auth` (ADR 0032), so the browser never sends it to `/projects`; the proxy sees no cookie and redirects every page to `/login`, so sign-in loops. Needs a decision: e.g. drop the proxy cookie check and rely on the client (D6 fallback), or have the Api set a second HttpOnly presence cookie with `Path=/`. The patch uses the first (proxy always passes).
2. **WS2 `BoardReadStore.GetBoard` returns 500** (`Common.Unexpected`): EF Core cannot translate `p.Id.Value == projectId`, the `join ... on task.Assignee.UserId.Value.Value`, nor the `orderby` on `Number.Value`; and null `Assignee.UserId`/`Reporter.UserId` throw "Nullable object must have a value" on materialisation. The patch compares `ProjectId` structs, drops the join (assignee names resolved in memory), orders in memory and projects `UserId?` before unwrapping. The project list endpoint is fine. Note `Api.Tests` do not cover this because Infrastructure read stores have no database-backed tests.
3. Lead: `web/package.json` already has `"e2e"`. CI `e2e` job runs `npx playwright test`, which will fail until items 1-2 are fixed.
