# WS1 report - Board drag and drop

Branch `Pablovide/feat-kanban-frontend-ws1`. Last commit: see `git log -1` (the report commit).

## Summary

The board is a working surface: dnd-kit drag and drop between and inside columns (mouse, touch, keyboard), the per-card "Move to..." menu,
the Backlog -> ToDo score dialog, the ToDo -> Doing assign dialog (continues the move with the version AssignTask wrote), New task, the
drag hint, pending state, error handling through `useStatusMessage`. ADR 0082 written (Accepted); 0083 unused. Lint, typecheck, build
pass; no raw colours or arbitrary values. Self-tested against the compose Api with a throwaway Playwright script (C11): new task + focus,
invalid drop (no request), score dialog + cancel + confirm, assign dialog + continue, keyboard drag, menu move, same-column reorder
persisting after reload, existing `smoke.spec.ts` green (4/4, run with a temporary config because the member password for global-setup
is not on this machine). Figma: NOT RUN (C1).

## Files

- `web/src/app/(app)/projects/[projectId]/page.tsx` (header, filters, hint, hosts `Board` and `NewTaskDialog`; filter logic unchanged).
- `web/src/components/board/`: `Board.tsx` (DndContext, local layout, `requestMove`, announcements, dialogs), `BoardColumn.tsx`,
  `BoardCard.tsx` (sortable `<li>` + `CardFace`), `MoveMenu.tsx`, `ScoreDialog.tsx`, `AssignDialog.tsx`, `NewTaskDialog.tsx`, `model.ts`,
  `useReducedMotion.ts`.
- `web/src/components/ui/TaskCard.tsx`: additive optional `linkProps` (ref/aria/draggable for the title link). `ColumnHeader.tsx` unchanged.
- `docs/adr/0082-board-drag-and-drop-with-dnd-kit.md`, this report.

## Decisions implemented

F1, F2 (sensors, SortableContext/column, overlay, announcements, reduced motion), F3 (not-droppable columns with reason text, no-op
drop), F4 (score dialog), F5 (pending = `aria-disabled`, not draggable; position via `useMoveTask`), F6/C10 (assign dialog), F8 (status
messages, 412 refetch, 404 -> `/projects`), F9, F10 (menu, layout), C2, C5, C12.

## Tests added

None committed (WS3 owns E2E). Throwaway script outside the repo (C11) covered the flows listed in the summary.

## Verification

| Command (from `web/`) | Result |
| --- | --- |
| `npm ci` | OK |
| `npm run lint` | pass |
| `npm run typecheck` | pass |
| `npm run build` | pass |
| grep `#hex`, `rgb(`, `hsl(`, `-\[` in touched files | 0 hits |
| `smoke.spec.ts` against `next start -p 3151` + compose Api (temp config, no global-setup) | 4 passed |
| self-test script (drag, dialogs, keyboard, menu, reorder + reload) | passed |
| `screens.spec.ts`, `api-*`, `admin.spec.ts` | NOT RUN (global-setup needs the member password, not available here) |
| Figma | NOT RUN (C1) |

## For WS3: selectors, texts, how to drive

**Regions/cards.** Column = `getByRole("region", { name: "Backlog"|"ToDo"|"Doing"|"Review"|"Done", exact: true })`. Card = `<li data-task-id>`
containing an `<article>`; the title is `getByRole("link", { name: <title> })` inside `heading level 3`. Link `aria-roledescription="sortable task"`;
`aria-disabled="true"` while its move is pending; `li[data-pending]` too. Done cards are not draggable. Column `data-drop-state` = `idle|valid|blocked`
(set during a drag). Blocked column shows text "Not an allowed move" / "Blocked" / "Done is final" (with sr-only "Cannot drop here: ").

**Header.** Buttons "Settings" (disabled), "+ New task" (enabled); "+ Add task" at the bottom of Backlog (opens the same dialog). Hint text:
"Drag & drop · keyboard: Space to pick up, arrows to move, Space to drop, Escape to cancel".

**New task dialog.** Heading level 2 "New task"; field `getByLabel("Title")`, `getByLabel("Description (optional)")`; buttons "Cancel", "Create task".
Empty title: inline "Enter a title." (no request). After success the dialog closes and the new card's link has focus (~100 ms later).

**Score dialog.** Heading "Score TP-n"; radios `getByRole("radio", { name: "5", exact: true })` (1,2,3,5,8,13); buttons "Cancel", "Move to ToDo" (disabled until a score).

**Assign dialog.** Heading "Assign TP-n"; search "Assignee" combobox, options `getByRole("option")` (members), "AI Agent" disabled; buttons "Cancel", "Assign and move to Doing".

**Move menu.** Button `getByRole("button", { name: "Move TP-n to…" })` (visible text "Move to…", `aria-haspopup="menu"`); `getByRole("menu")`; items
`getByRole("menuitem", { name: "Doing" })` (name includes the reason for refused ones, e.g. "ToDoNot an allowed move", `aria-disabled`). Keys: Enter/Space/ArrowDown open,
arrows/Home/End move, Escape closes + returns focus.

**Status messages** (live region, from `useStatusMessage`): 412 -> "This task changed since you opened it. Review the latest version and try again." (warning);
409 -> server `detail`; network -> "Could not reach the server. Check your connection and try again."; 404 -> "This task or project was not found, or you no longer have access to it."
then `/projects`.

**Announcements** (live region, dnd-kit): "Picked up TP-12 in Backlog.", "Moved to Doing, position 3 of 5.", "TP-12 cannot move from Backlog to Done: Not an allowed move.",
"Dropped TP-12 in Doing, position 3 of 5.", "Move cancelled. TP-12 stays in Backlog.".

**Mouse drag (Playwright).** `await card.scrollIntoViewIfNeeded()` (columns scroll); `mouse.move(centre)`, `mouse.down()`, one small `mouse.move(+10,+10,{steps:3})`
(activation distance is 5 px), then `mouse.move(target, {steps: 12})` to a point over the target column (over a card = before it; over empty column background = end), `mouse.up()`.
**Wait ~100-500 ms after `up()` before clicking inside the dialog it opens**: dnd-kit swallows a click for a short moment after a drag (a click inside that window never reaches React).
Dropping on an invalid column sends no request (`page.on("request")` stays empty).

**Keyboard drag.** Focus the title link (`link.focus()`), `keyboard.press("Space")`, `ArrowRight`/`ArrowLeft` (columns) / `ArrowUp`/`ArrowDown` (inside), `Space` (or Enter) to drop,
`Escape` cancels; wait ~200 ms between keys. Enter on the focused link (no drag) navigates to the task. After a keyboard drop the link is focused again.

## C13: existing selectors

Nothing renamed. Added: the hint text, enabled "+ New task" (was disabled; `screens.spec.ts` only screenshots), "Move to…" buttons and "+ Add task" inside columns.
`getByRole("article")` count and `heading level 3` unchanged. The "No tasks" text is still shown in empty columns.

## DECISION items

- Space picks up, Enter opens the link (not both): keeps the link reachable. Rejected: Enter picks up; separate drag handle.
- Collision: `pointerWithin` -> card under pointer, else closest card of the column (`closestCenter`), else the column; keyboard `closestCorners`.
- Refused columns stay droppable-enabled (announce + no-op) instead of disabled, so keyboard users hear why.
- While a dialog is open the card is shown back in its origin place (cache untouched), not pending.
- Filtered view: the drop index is mapped to the FULL column (`fullIndexFromVisible`); position from full-column neighbours.
- No "+" in the Backlog ColumnHeader: both Figma PNGs show "+ Add task" as text under the Backlog cards, so that is built (ghost button), `ColumnHeader` untouched.
- Local layout during drag, held until the optimistic cache update (or 600 ms) after a started move to avoid a one-frame jump.
- Score dialog confirm requires a score (server requires it for Backlog -> ToDo).
- 412: explicit board refetch in addition to the hook's (the hook skips it when another move is in flight).
- Created card focus delayed 100 ms so the closing dialog does not steal it back.
- Done cards not draggable (every drop from Done is refused by `canDrop`).

## Requests for changes outside owned files

- `docs/design/components.md` (WS0/lead): list `MoveMenu`, `ScoreDialog`, `AssignDialog`, `NewTaskDialog`, the drop-zone state and the pending card as "code-only, not in Figma".
- None for lead-only files.
