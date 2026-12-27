# WS2 report - Fixed shell, optimistic unassign, E2E

State: parts A, B and C done, on the stack rebuilt with WS0 and WS1. The whole suite is green, with the reruns listed below.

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
`screens/task-detail-scrolled.png`, `screens/card-unassigned.png`.

Part C: `web/e2e/api-done-sync-unassign.spec.ts` (new), `support.ts`, and the adapted specs listed below.

## Decisions covered

S5, S2 (web), C2 (no timeline line), C10, C11. ADR 0161 is not used: no documented layout rule changed.

## Tests added

- `shell-scroll.spec.ts`, each at 1440x900 and 1280x800 (12): task detail with an expanded diff and long lists; an activity link brings
  its comment into view; keyboard focus on an off-screen control scrolls the content region; board with a long column; project settings
  with a long member list; admin with a long user list. It uses the stub and a repository sync: suite group 1.
- `logic.spec.ts`: moveCardInBoard clears the assignee into Backlog and ToDo only (all 25 pairs).
- `board.spec.ts`: dragging an assigned card to ToDo shows Unassigned at once and after reload; a failed move puts the assignee back;
  dragging the unassigned card to Doing opens the assign dialog; score dialog says the assignee will be removed.

- `api-done-sync-unassign.spec.ts` (8, suite group 1): Review to Done queues a sync that succeeds; two quick Done moves produce one sync;
  reopening a Done task queues no sync; Done without a repository works and syncs nothing; every move into Backlog or ToDo unassigns the
  task (8 pairs, branch and hand-over history kept); the analyst's promotion to ToDo unassigns the task; missing context hands the task
  back to the delegator; a run cannot be retried after a person moved the agent's task back (409 `Tasks.AgentNotAssigned`).
- `agent-handover-ui.spec.ts`: retry is disabled with its reason once a person moved the agent's task back to ToDo (the Retry check).

## Existing specs changed

An assignee given in Backlog no longer survives the promotion, so these assign after the move to ToDo:

| Spec | Change |
|---|---|
| `api-kanban` "full lifecycle" | Expects no assignee after ToDo, assigns again, then expects Ada in Doing, Review and Done |
| `api-kanban` "every new move pair succeeds" | Expects `assignee: null` instead of Ada |
| `api-kanban` `taskIn`, "invalid transitions...", "blocked task: forward move 409..." | Setup order only |
| `api-pipeline` `readyTask`, `agent-handover-ui` `seed`, `api-ai-claude-code` pipeline pass, `pipeline-live` | Setup order only (`pipeline-live` is opt-in and was NOT RUN) |
| `support.ts` `dragCard` | Waits until the drop animation of the previous drag is over (below) |

`api-analyst`, `screens`, `api-attachments-links` and `task-detail-edit` needed no change.

## Verification, part C

The suite ran on :3000 in the groups of `lead-notes.md`, in parallel, `smoke` last and alone. Final code:

| Group | Result |
|---|---|
| 1, with `api-done-sync-unassign` and `shell-scroll` | 132 passed, 30 skipped (opt-in AI, live and address-filter cases) |
| 2 | 33 passed |
| 3 without `smoke` | 183 passed, 1 skipped |
| `smoke`, alone | 3 passed, 1 failed; 4 passed after the clean-up below |
| `npm run lint`, `npm run typecheck` | exit 0 |

Every failure on the way:

| Failure | Cause | Rerun |
|---|---|---|
| `api-kanban` "invalid transitions...", "blocked task: forward move..." | Setup assigned before ToDo | Fixed, 13 of 13 |
| `board` "keyboard drag into an empty column" (ended on `/login`) | Logout in `smoke` (below) | 3 of 3, then 8 of 8 |
| `board` "create a task...", "dragging the unassigned card to Doing..." | The second of two chained drags did not start: the overlay of the first drop covers the card for 250 ms | Also failed alone (1 of 3 and 1 of 1); after the `dragCard` fix 8 of 8 each |
| `board` "...shows Unassigned at once and after reload" | My test reloaded before the navigation back had ended | Fixed, 8 of 8 |
| `smoke` "sign in, browse projects..." (2 blocked cards, not 1) | The failed `api-kanban` run left TP-37 blocked in the seeded project; I unblocked it | 4 of 4 |

**Suite rule found.** A logout ends every session of the user (`AuthService.LogoutAsync`, a recorded decision). `smoke` logs the
administrator out, and the UI specs of the other groups use the same account, so running it beside them sends one of them to `/login`
now and then. Confirmed with two sessions of one user: logout of the first, then refresh of the second answers 401. It also explains
the `/login` failure of part A. Run `smoke` alone.

## Verification, parts A and B (before the rebuild)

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
  one passed its optimistic part. Both pass on the rebuilt stack.
- "reordering inside a column persists after a reload": the reload ended on `/login`. 5 of 5 passed when repeated alone. One base-code
  run (:3000) of the activity link test timed out at the same time, because the task page did not show its sections; it had failed on
  the document height in the run before. Three suites were running in parallel. Cause found in part C: the logout in `smoke`.

Side effects: dnd, the Move menu and status messages are covered by `board.spec.ts`, `/login` by `smoke.spec.ts`; the side panel still
scrolls with the content. Retry on a task the agent lost: `retryDisabledReason` already answers "The task is no longer assigned to the
AI Agent."; part C checks it in the browser.
NOT RUN: `dotnet` build and tests (no backend file touched), the opt-in live specs, a mobile browser for `dvh`.

## DECISION items

1. `h-screen max-h-dvh` instead of `h-dvh` with an `h-screen` fallback: same height, but independent of the order of the generated classes.
2. The settings and admin tests pad the list answer in the browser, so the pages are long on any stack and no users are left behind.
3. The shell spec runs a real stub pipeline for its diff and skips the task tests without outbound network, like the other pipeline specs.
4. The dialog sentence is part of the dialog description, so screen readers announce it when the dialog opens.
5. The task side panel is not made a second fixed column; it was not one.
6. "One sync" is counted in the Worker log, two messages handled for the project (the link and one for both moves), as C12 allows.
7. The chained-drag failure is fixed in the test helper, not in the product: a person cannot start a second drag within 250 ms.

## Defects

No product defect found in part C. Cosmetic, there before this batch: with many projects the sidebar entries shrink a little before
the project list starts to scroll.

## Requests outside owned files

- `lead-notes.md` (lead): move `smoke` out of group 3 and run it alone; add `api-done-sync-unassign` and `shell-scroll` to group 1.
