# WS2 report - Fixed shell, optimistic unassign, E2E

State: parts A and B done. **Part C is open**: it needs the stack rebuilt with WS0 and WS1.

## Summary

- The document no longer scrolls inside the app; the side navigation stays in place. One fix in the shell, no page changed.
- A card moved into Backlog or ToDo shows Unassigned at once; a failed move puts the assignee back. The score dialog says that the
  assignee will be removed.

## Root cause (S5)

C10 is confirmed. `main` was `overflow-auto` but not positioned, so absolutely positioned content had the initial containing block, was
not clipped by `main` and extended the document. Measured on the base code (:3000), document and content scrolled to the bottom:

| Page | Viewport | Document scrollHeight / scrollTop | Scrolling region, scrollTop | Sidebar top / bottom | Escaping elements |
|---|---|---|---|---|---|
| Task, expanded diff, 12 comments | 1440x900 | 1274 / **374** | `main`, 4246 | **-374** / 526 | 4 `span.sr-only` in `td`, Change proposal |
| same | 1280x800 | 1274 / **474** | `main`, 4346 | **-474** / 326 | same |
| Project settings, 40 members | 1440x900 | 2286 / **1386** | `main`, 1911 | **-1386** / -486 | `div.sr-only`, sync status in Repository |
| same | 1280x800 | 2286 / **1486** | `main`, 2011 | **-1486** / -686 | same |
| Board, 14 cards in Backlog | both | one viewport / 0 | the column, 1400 and 1724 | 0 | none |
| Admin, 40 users | both | one viewport / 0 | `main`, 1791 and 3651 | 0 | none |

New against the lead's notes: project settings has the defect too, as soon as its member list is long.
After the fix, every row has a document of one viewport, scrollTop 0, sidebar top 0, no escaping element; the regions scroll as before.

Fix: `relative` on `main` (and on the sidebar, which had the same latent gap); shell height `h-screen max-h-dvh`.

## Files

`web/src/app/(app)/layout.tsx`, `components/shell/Sidebar.tsx`, `components/board/Board.tsx`, `components/board/ScoreDialog.tsx`,
`lib/board/cache.ts`; `web/e2e/shell-scroll.spec.ts` (new), `board.spec.ts`, `logic.spec.ts`; `docs/design/components.md`;
`screens/task-detail-scrolled.png`.

## Decisions covered

S5, S2 (web), C2 (no timeline line), C10, C11. ADR 0161 is not used: no documented layout rule changed.

## Tests added

- `shell-scroll.spec.ts`, each at 1440x900 and 1280x800 (12): task detail with an expanded diff and long lists; an activity link brings
  its comment into view; keyboard focus on an off-screen control scrolls the content region; board with a long column; project settings
  with a long member list; admin with a long user list. It uses the stub and a repository sync: suite group 1.
- `logic.spec.ts`: moveCardInBoard clears the assignee into Backlog and ToDo only (all 25 pairs).
- `board.spec.ts`: dragging an assigned card to ToDo shows Unassigned at once and after reload; a failed move puts the assignee back;
  dragging the unassigned card to Doing opens the assign dialog; score dialog says the assignee will be removed.

Existing assertions changed so far: none.

## Verification

Web build of this worktree on :3102 against the running api, which predates WS0.

| Command | Result |
|---|---|
| `npm run lint`, `npm run typecheck`, `npm run build` | exit 0 |
| Raw colours / arbitrary values in the changed `src` lines | none |
| `shell-scroll.spec.ts`, base code (:3000) | 8 failed, 4 passed (board and admin do not have the defect) |
| `shell-scroll.spec.ts`, fixed (:3102) | 12 passed |
| `logic.spec.ts` | 147 passed |
| `board`, `task-attachments-links`, `task-detail-edit` | 30 passed, 3 failed (below) |
| `smoke`, `admin` | 8 passed |

The three failures:

- "...shows Unassigned at once and after reload" and "dragging the unassigned card to Doing...": the old api keeps the assignee. The first
  one passed its optimistic part. **Both are unproven until the stack is rebuilt.**
- "reordering inside a column persists after a reload": the reload ended on `/login`. 5 of 5 passed when repeated alone. One base-code
  run (:3000) of the activity link test timed out at the same time, because the task page did not show its sections; it had failed on
  the document height in the run before. Three suites were running in parallel. The cause was not found.

Side effects: dnd, the Move menu and status messages are covered by `board.spec.ts`, `/login` by `smoke.spec.ts`; the side panel still
scrolls with the content. Retry on a task the agent lost: `retryDisabledReason` already answers "The task is no longer assigned to the
AI Agent." and its existing logic case passes; not yet seen in the browser.
NOT RUN: `dotnet` build and tests (no backend file touched), suite group 1 except `shell-scroll`, a mobile browser for `dvh`.

## DECISION items

1. `h-screen max-h-dvh` instead of `h-dvh` with an `h-screen` fallback: same height, but independent of the order of the generated classes.
2. The settings and admin tests pad the list answer in the browser, so the pages are long on any stack and no users are left behind.
3. The shell spec runs a real stub pipeline for its diff and skips the task tests without outbound network, like the other pipeline specs.
4. The dialog sentence is part of the dialog description, so screen readers announce it when the dialog opens.
5. The task side panel is not made a second fixed column; it was not one.

## Open: part C

- `api-done-sync-unassign.spec.ts`, `card-unassigned.png` (written by the board test), the whole suite, the Retry check in the browser.
- Existing specs that assign before the move to ToDo and will lose that assignee: `agent-handover-ui` (`seed`), `api-pipeline`
  (`readyTask` and two tests), `pipeline-live`; `api-kanban`, `api-analyst` and `screens` are still to be checked.

## Requests outside owned files

None.
