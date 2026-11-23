# WS3 report - E2E and screenshots

Branch `Pablovide/feat-kanban-frontend-ws3`. Last commit: see `git log -1` (the report commit follows `939afa4`).

## Summary

Playwright coverage of F13 against the compose stack (`http://localhost:3000`, built from the integrated tree): 44 logic tests,
10 board tests, 7 task detail tests, 6 new screenshot tests; the 7 requested screenshots are committed. The whole suite
(98 tests: 96 passed, 2 `test.fixme`) was green twice in a row (1.7 min each); the new specs alone (61 tests: 59 passed, 2 fixme)
were green twice more (23.7 s and 1.4 min). Two product bugs found (both `test.fixme`), one observation. Lint, typecheck, build pass.
ADR 0085 written (Accepted). Figma: NOT RUN (C1), not needed for E2E.

## Files

- `web/e2e/logic.spec.ts` (new), `web/e2e/board.spec.ts` (new), `web/e2e/task-detail-edit.spec.ts` (new).
- `web/e2e/support.ts`: additions only (existing helpers keep their behaviour, `signIn` gained the 429 retry of the boot refresh):
  `sfx`, `letters`, `as`, `etagOf`, `kanbanSessions`, `createThrowawayProject`, `archiveProject`, `apiCreateTask/GetTask/Move/Assign/Block/Patch`,
  `apiBoardTitles`, `column`, `cardLink`, `openProjectBoard`, `dragCard`, `settleAfterDrag`, `trackTaskWrites`, `gotoApp`, `reloadApp`.
- `web/e2e/screens.spec.ts`: board test now also asserts enabled "+ New task", disabled "Settings", the drag hint; new describe
  "kanban screenshots" (6 tests).
- `docs/orchestration/kanban-frontend/screens/`: `board-idle`, `board-drag`, `score-dialog`, `new-task-dialog`, `task-detail-edit`,
  `reassign-dialog`, `task-blocked` (1440x900; the detail ones are full page).
- `docs/adr/0085-board-e2e-strategy.md`, this report.

## Decisions implemented

F13 (all bullets), F3/F4/F5/F6/F7/F8/F9/F10 as exercised, C6 (pure modules imported under the Playwright runner), C11 (read from the
reports, no compose action), C12 (0085), C13 (no existing selector renamed).

## Tests added

Counts per spec (before -> after, `--list`): admin 4 -> 4, api-admin 14 -> 14, api-kanban 8 -> 8, smoke 4 -> 4, screens 1 -> 7,
logic 0 -> 44, board 0 -> 10, task-detail-edit 0 -> 7. Total 31 -> 98.

- `logic.spec.ts` (44): all 25 from/to pairs of `canDrop` against the `ForDrag` switch, the exact 8 valid pairs, score/assignee
  requirements, the blocked rule (forward refused, backward and reorder allowed, invalid pair stays "not allowed"), `positionAt`
  (empty, top, bottom, between, clamping, exhausted gap, non-finite), `fullIndexFromVisible`, `moveCardInBoard` (cross-column,
  same column, null position, clamping, unknown ids, identity of untouched columns, no mutation), `replaceCardVersion`.
- `board.spec.ts` (10, 1 fixme): create through the UI then Backlog->ToDo with score (cancel first, body `{to, score}`), ToDo->Doing
  through the assign dialog, Doing->Review->Done, Done not draggable; invalid drops send no request; reorder persists after reload
  (PATCH `{position}`); keyboard drag moves a card and Enter opens it; Escape cancels; "Move to..." menu (refused items disabled with
  reason, keyboard choose, score dialog); blocked card refused forward (menu + drag, `data-drop-state="blocked"`) and allowed back;
  concurrent edit (card moved through the API first -> 412 message, fresh board with the other score, next drag works); access
  revoked on a throwaway project/team/user -> `/projects` with the not-found message; fixme: keyboard drag into an empty column.
- `task-detail-edit.spec.ts` (7, 1 fixme): edit title+description (Cancel, Escape, empty title, Save, reload); 412 path (message, text
  kept, second Save succeeds); comments (add, other member's comment has no Edit, reply in the replies list, edit own with Save
  disabled until changed, reload); assign to ada (AI Agent option disabled); reassign to grace with branch + note (history shows the
  note); block with reason and clear block; fixme: assign dialog closes.
- Every UI test uses a project created for the describe (ada + grace members) and unique card titles; projects are archived afterwards.

## Verification

| Command (from `web/`) | Result |
| --- | --- |
| `npm ci` | OK |
| `npm run lint` | pass (0 warnings) |
| `npm run typecheck` | pass (`tsconfig.json` includes `**/*.ts`, so `e2e/` is type-checked) |
| `npm run build` | pass |
| grep `#hex`, `rgb(`, `hsl(`, `-\[` in the touched e2e files | 0 hits |
| whole suite, run 1 | 96 passed, 2 skipped (fixme), 1.7 min |
| whole suite, run 2 | 96 passed, 2 skipped (fixme), 1.7 min |
| new specs only (board, task-detail-edit, logic), run 1 / run 2 | 59 passed, 2 skipped each; 23.7 s / 1.4 min |
| baseline before my specs | 31 passed, 13.5 s |
| Figma | NOT RUN (C1) |

Running Playwright rewrote the walking-skeleton and users-rbac screenshots; those were restored with `git restore` and not committed.

## Flaky cases seen and how they were fixed

1. **Mass failures at /login (existing smoke test and several of mine).** The first full run with my specs failed 4 tests, the second 3.
   Cause: every full page load boots the session with `POST /auth/refresh`, limited to 60/min per IP (`DefaultRefreshPermitLimit`);
   the suite exceeded it and the app bounced to `/login`. Fix: `signIn`/`gotoApp`/`reloadApp` wait for the 429's window and load the
   URL again, and `openProjectBoard` uses the sidebar link (no extra boot). A first version of `reloadApp` re-reloaded `/login` after a
   429 (landed on /projects) and failed once; it now reloads, then re-loads the original URL. That is also why one run of the new specs
   took 1.4 min instead of 24 s (a wait for the window).
2. **"Move to..." menu closed under the test.** The menu closes on any scroll; clicking a card below the fold scrolled it. Fix:
   `openMoveMenu` scrolls first and retries until the menu stays open. A refused (`aria-disabled`) item is clicked with
   `dispatchEvent("click")` because Playwright waits for it to be enabled.
3. No other flake in 4 whole-suite/new-spec repetitions (the menu test also passed 3/3 and the comment test 8/8 in isolation).

## Product bugs found

1. **`kbd-empty-column` (WS1, `Board.tsx` keyboard sensor).** With the keyboard, ArrowRight/ArrowLeft does not move a card into an
   EMPTY column: no "Moved to ..." announcement, Space drops it in place. The same drag into a column that holds a card works.
   Evidence: debug run with one card in Doing and an empty Review (Space, ArrowRight, Space -> `Dropped ... in Doing, position 1 of 1`);
   with a card in Review the announcement is "Moved to Review, position 2 of 2". F10 asks for a keyboard drag that reaches every
   column. Test: `board.spec.ts` "keyboard drag into an empty column ... (finding kbd-empty-column)" is `test.fixme` (own empty project).
2. **`assign-dialog-stays-open` (WS2, `AssigneeControl.tsx`).** After "Assign" succeeds the dialog stays open and becomes the
   "Reassign TP-n" form. `AssignForm` passes `onClose` as `mutate({ onSuccess })`; the cache update makes the task assigned, which swaps
   `AssignForm` for `ReassignForm` before the mutate-level callback runs, and the callback is dropped with the unmounted form.
   Evidence: screenshot of the dialog after clicking Assign (title "Reassign ...", Grace listed, empty note). Test:
   `task-detail-edit.spec.ts` "the assign dialog closes ..." is `test.fixme`; the assign test asserts the assignment itself. Fix idea
   (not applied): close from the hook's `onSuccess` (`useMutation` option) or from the parent when `task.assignee` changes.
3. **Observation `stale-untouched-field`, not a fixme.** After a 412 the form keeps the description it was opened with, so the second
   Save sends it (it now differs from the refetched value) and overwrites the other person's description with the original.
   Contract F8 only requires the message, the kept text and a working second Save, which pass; the lead may prefer to send only fields
   the user changed.
4. Minor: after the 404 redirect the projects page still lists the revoked project until a reload (`staleTime` 30 s; the test asserts
   it is gone after a reload).

## DECISION items

- **Pure modules under the Playwright runner** (`logic.spec.ts` imports `src/lib/board/*` directly): feasible, so the UI-only fallback of
  F13 was not needed. Rejected: UI-only coverage, a unit-test runner.
- **One throwaway project per UI describe** (admin API, ada + grace via a team, archived afterwards) instead of the seeded
  "TaskPilot Platform": empty boards, deterministic drop targets, no cross-test coupling. Rejected: unique cards in the seeded project
  (long columns make drop targets and screenshots unstable).
- **State is seeded through the API** where the UI is not under test (cards in ToDo/Doing/Review, blocked, assigned); the UI covers
  the gestures.
- **Concurrent edit = the card is moved through the API first** (Backlog->ToDo with score 3), then dragged Backlog->ToDo in the UI with
  score 13: the server answers 412 on the stale `If-Match`, the board shows the card in ToDo with score 3.
- **Access revoked = a member of a throwaway team is revoked mid-session**; the next write (menu move) answers 404 -> redirect. Only
  the grant created by the test is revoked; the project is then archived.
- **Refresh-rate-limit handling lives in the helpers** (not in the config, which is lead-only): see ADR 0085.
- **Screenshots**: project with fixed titles, mid-drag with a Backlog card held over ToDo (Doing/Review/Done show "Not an allowed move"),
  dates and the project key vary between runs.

## Requests for changes outside owned files

- WS1 `web/src/components/board/Board.tsx`: fix `kbd-empty-column`, then remove `test.fixme` from the board test.
- WS2 `web/src/components/task/AssigneeControl.tsx`: fix `assign-dialog-stays-open`, then remove `test.fixme` from the task detail test.
- Lead (optional): set `RateLimiting__Refresh__PermitLimit` (e.g. 600) in `docker-compose.yml` and `.github/workflows/ci.yml` next to the
  login setting (ADR 0079); the helpers cope with 429, but a CI run would no longer wait.
- Lead (optional): decide on `stale-untouched-field` (send only changed fields after a 412 refetch).
- `docs/adr/README.md`: add 0085 (not edited by me).
