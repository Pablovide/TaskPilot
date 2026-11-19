# ADR 0082 - Board drag and drop with dnd-kit

- Status: Accepted
- Date: 2026-11-19
- Implements: [0016](0016-done-is-terminal.md) and [0017](0017-blocked-tasks-go-back-only.md) (rules mirrored for feedback), [0069](0069-manual-backlog-to-todo-promotion.md) (score dialog)
- Relates to: [0058](0058-client-side-board-filtering.md) (filtered counts), [0080](0080-client-write-path-etag-and-optimistic-board-move.md) (the move hook this UI calls)

## Context

Task 3.3 makes the board a working surface: cards move between columns and inside a column with mouse, touch and keyboard, and a
non-drag alternative must exist (report NFR). The card is a link to the task detail (a click must keep opening it). Rules about which
column accepts which card live in one pure module (`lib/board/transitions.ts`); the request, position maths and optimistic cache are
in `useMoveTask` (ADR 0080). This ADR settles the UI.

## Decision

- **Library and structure.** `@dnd-kit/core` + `@dnd-kit/sortable`: one `DndContext` per board (`components/board/Board.tsx`), one
  `SortableContext` per column, each column also a droppable (`column:<Status>`) so an empty column accepts a card. `DragOverlay`
  renders the `TaskCard` `dragging` variant (`aria-hidden`, no link).
- **Local layout while dragging.** The board keeps the visible card ids per column in local state during a drag (the dnd-kit
  multi-container pattern); the TanStack cache is NOT touched until the drop. A drop calls the one decision point `requestMove`, which
  opens a dialog or calls `useMoveTask.move`. After a drop that starts a request the local layout is held until the optimistic cache
  update renders (no one-frame jump back).
- **Sensors.** `PointerSensor` with `activationConstraint.distance = 5` (a click is a click; dnd-kit swallows the click that ends a
  real drag), `TouchSensor` with `delay = 250ms, tolerance = 8px`, `KeyboardSensor` with `sortableKeyboardCoordinates` and
  `keyboardCodes = { start: [Space], cancel: [Escape], end: [Space, Enter] }`.
- **Card / link / keyboard.** The sortable element is the `<li>`; pointer and touch listeners sit on it. The title link stays the
  single focusable element of the card and is the keyboard drag handle (`setActivatorNodeRef`): Tab reaches it, **Enter opens the task
  (native link), Space picks the card up**, arrows move, Space or Enter drops, Escape cancels. Rejected: Enter also picking up (the
  link would become unreachable by keyboard), a separate drag-handle button (a second tab stop per card and a wasted corner of a small
  card). The "Move to..." button is a second tab stop inside the card and never starts a drag (it stops `pointerdown`, and the
  keyboard activator only reacts to the link).
- **Collision detection.** Custom: `pointerWithin` first; when the pointer is over a card that card wins; when it is over the column
  background, the closest card of that column by `closestCenter` (so gaps between cards do not jump to "end of column"), or the column
  itself when it is empty; with no pointer (keyboard) `closestCorners`, the dnd-kit recommendation for keyboard navigation across
  sortable containers.
- **Not droppable columns (F3).** While a card is dragged each column asks `canDrop(card, column)`. A column that refuses is marked
  with the token style (dashed border, dimmed) and visible text with the reason ("Done is final", "Blocked", "Not an allowed move",
  prefixed by a screen-reader-only "Cannot drop here:"). Droppables stay enabled so the keyboard and the announcement can report the
  refusal; hovering one puts the card back in its origin layout, and a drop there is a no-op: no request, announced. Done cards are
  not draggable at all (every drop from Done is refused).
- **Announcements.** `accessibility.announcements` in plain English with card keys and column names: "Picked up TP-12 in Backlog.",
  "Moved to Doing, position 3 of 5.", "TP-12 cannot move from Backlog to Done: Not an allowed move.", "Dropped TP-12 in Doing, position
  3 of 5.", "Move cancelled. TP-12 stays in Backlog.". The landing index is computed by the same function the handlers use. The
  screen-reader instructions name Space, arrows, Escape, Enter and the Move to menu.
- **Dialogs.** Backlog -> ToDo opens the score dialog (`ScorePicker`, copy says the analyst is optional, confirm needs a score).
  ToDo -> Doing on an unassigned card opens an assign dialog (`AssigneePicker` + `useAssignTask`, If-Match = the card's current
  version); on success the move continues (the hook reads the version the assignment wrote). Cancel in either closes the dialog and
  nothing changed. While a dialog is open the card is shown back in its origin place (the cache is untouched), not in a pending state.
- **Move to... menu.** WAI-ARIA menu button per card (portalled, fixed-positioned popup so the scrolling column cannot clip it);
  lists the other columns, refused ones `aria-disabled` with the reason as text; choosing one runs `requestMove(card, column, end)`:
  the same flow as a drop at the bottom of that column, dialogs included.
- **Pending.** A card whose move is in flight (`pendingIds`) is not draggable, has `aria-disabled` on its link, is dimmed and its menu
  is disabled.
- **Filtered view.** Drag works while a filter or search hides cards. The visible drop index is mapped to an index in the FULL column
  with `fullIndexFromVisible`; the position is computed from the neighbours in the full column, never from the filtered view, so a
  hidden card is never jumped over by accident and the persisted order is the same whatever the filter was.
- **Errors.** `useMoveTask` rolls back; the board shows `describeWriteError` text through `useStatusMessage` (warning for 412, which
  also refetches the board; danger otherwise); 404 shows the message and navigates to `/projects`. Assignment errors stay inline in the
  assign dialog.
- **Motion.** `prefers-reduced-motion: reduce`: no drop animation, no sortable transition, no colour transition on columns.
- **New task.** "+ New task" in the header and "+ Add task" under the Backlog cards (what both Figma exports show; there is no "+" in
  the column header). The created card receives focus.

## Options considered

- `@dnd-kit/react` (the new package): not needed, `core` works with React 19 / Next 16.
- Updating the cache on every `dragover` (optimistic hover): rejected, it fights the optimistic move and the rollback.
- Keeping refused columns droppable-disabled: rejected, keyboard users would never hear why a column is skipped.
- Enter and Space both picking up: rejected, see above.

## Consequences

The card's link can be activated by keyboard only with Enter, and picked up only with Space. dnd-kit swallows a `click` for a few
tens of milliseconds after a pointer drag ends, so an automated test must wait briefly after a drop before clicking inside the dialog
that opened. The Move to menu is the documented non-drag path for tests and for assistive technology.
