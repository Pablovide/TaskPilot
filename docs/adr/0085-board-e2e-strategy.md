# ADR 0085 - Board E2E strategy

- Status: Accepted
- Date: 2026-11-19
- Implements: F13 of task 3.3 (`docs/orchestration/kanban-frontend/contract.md`)
- Relates to: [0064](0064-screenshots-as-review-artifacts.md) (screenshots), [0079](0079-e2e-login-fixture-and-login-rate-limit-setting.md) (shared logins, rate limit), [0082](0082-board-drag-and-drop-with-dnd-kit.md) (what is being driven), [0084](0084-task-detail-writes.md)

## Context

The board (drag and drop, dialogs, "Move to..." menu) and the task detail writes need browser tests against the compose stack. Three
things make that awkward: dnd-kit only reacts to real pointer and keyboard events, the dev database is shared with every earlier
run and with the other specs, and the repository has no unit-test runner for the pure board modules (`transitions.ts`,
`position.ts`, `cache.ts`).

## Decision

- **Pure logic runs under the Playwright runner, without a page.** `web/e2e/logic.spec.ts` imports the three modules straight from
  `web/src/lib/board/` (they import only types, contract C6). Playwright transpiles the TypeScript itself, so the Next tsconfig and the
  `@/` alias are not needed. The transitions table is checked pair by pair (all 25) against an expectation written in the test from
  the `switch` of `TaskTransitions.ForDrag`, independent of the module. Rejected: covering the logic only through UI E2E (the
  exhausted-gap and filtered-index cases cannot be reached from the UI) and adding a unit-test runner (no new packages).
- **Mouse drags are driven with `page.mouse`, never `dragTo`.** `dragCard` presses on the card, moves 10 px in three steps (past the
  5 px activation distance), moves to the target in 14 steps and releases. A target is "before card X" (drop on that card) or the
  column background below its last card (end of column). It can hold the button down for a mid-drag assertion or screenshot.
  After a drop that opens a dialog the test waits for the dialog to be visible and then 500 ms before clicking inside it, because
  dnd-kit swallows a click that follows a drag.
- **Keyboard drags use the documented keys:** focus the title link, Space, arrows (waiting for the announcement or about 200 ms
  between keys), Space; Escape cancels; Enter opens the task. Live-region text (dnd-kit announcements, status messages) is asserted
  with `getByText`, status messages through the `role="status"` and `role="alert"` regions of `StatusMessage`.
- **"No request" is asserted, not assumed.** `trackTaskWrites` records every POST, PATCH and PUT to `/api/v1/tasks/...` through
  `page.on("request")`; the invalid-drop and blocked-forward tests assert the list stays empty, and the move tests assert the body
  (`{ to, score }`, `{ position }`).
- **Data isolation on the shared database.** Each UI spec creates a project of its own through the admin API (a team with ada and grace,
  one project, one grant) in `beforeAll`, creates every card with a unique title (`E2E <label> <timestamp+random>`), seeds state through
  the API (move, assign, block) instead of through the UI where the UI is not what is tested, and archives the project in `afterAll`.
  Nothing is deleted and nothing seeded is touched, so tests do not depend on each other, on order, or on earlier runs. The access
  revoked case creates its own user, team and project and revokes only the grant it created.
- **Sessions.** UI tests sign in through the API (`signIn`) and the API helpers use the shared tokens of the global setup. Every full
  page load boots the session with `POST /auth/refresh`, limited to 60 per minute per IP, which a long UI run can reach.
  `gotoApp` and `reloadApp` load a page and, when that refresh answers 429, wait for the window and load the original URL again;
  `signIn` uses them, and `openProjectBoard` follows the sidebar link (client-side navigation, no boot) when it can.
- **Findings are `test.fixme`, not weakened.** A test that exposes a product bug keeps asserting the contract behaviour and is marked
  `test.fixme` with a comment naming the finding; the report lists it with the evidence, and the owner of the code un-fixmes it.
- **Screenshots** (1440x900) come from `screens.spec.ts`, in a describe of its own with a seeded project of fixed card titles, written
  to `docs/orchestration/kanban-frontend/screens/` (override: `KANBAN_SCREENSHOT_DIR`).

## Consequences

- The whole suite runs in about 1.7 minutes on a warm stack; the 61 new tests alone in about 25 seconds, or longer by up to a minute
  when the refresh limiter is hit and a helper waits for its window.
- Every run leaves a few archived `E2E Board ...` projects and teams (like the admin specs do); a throwaway database is the way to
  clean up.
- A change to the board's accessible names (region names, "Move TKT to...", dialog titles, `data-drop-state`) breaks these tests on
  purpose: they are the contract for the drag UI.
- Raising `RateLimiting__Refresh__PermitLimit` in the CI and compose environment (as 0079 did for login) would remove the 429 waits;
  that setting is outside this workstream.
