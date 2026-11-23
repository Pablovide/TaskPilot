# Kanban frontend - cross-review 1 (read-only)

Reviewer: Claude Code, branch `Pablovide/feat-kanban-frontend-review1` (from `feat-kanban-frontend`, WS0-WS3 + N10). Only this file was
changed. Probes ran against the compose stack at `http://localhost:3000` with throwaway Playwright / API scripts kept outside the repo.

## What was checked (probe counts)

- Code read: contract F1-F13 / C1-C14, `transitions.ts` vs `TaskTransitions.ForDrag` + `TaskItem` guards, `taskMutations.ts`, `client.ts`,
  `problem.ts`, Board / BoardColumn / BoardCard / MoveMenu, Dialog, StatusMessage, task components, all e2e spec titles, 7 screenshots.
- API probes (25): every forbidden or invalid move, 428 / 400 (weak tag) / 412, blocked forward / back / reorder, reorder in Done, 404,
  outsider, reassign without note / branch, same assignee, agent 501, empty block reason, 201-char title, empty comment, empty patch,
  foreign comment edit. Every rule is also enforced by the server with the code the UI maps (`describeWriteError`): **none client-only**.
- Request watch (14 writes: move, reorder, assign, reassign, block, unblock, edit, comment): `If-Match` present exactly on
  UpdateTask / MoveTask / AssignTask / BlockTask / UnblockTask, absent on AddComment; merge-patch content type correct; a Save right after
  AddComment sent the fresh ETag (no 412).
- Rollback (10 scenarios, `page.route`): MoveTask 409 / 412 / abort / 500 / 400 / 404 and reorder PATCH 409 / 412 / abort / 404. All roll
  the card back, show the right message (server `detail`, fixed 412 sentence, network hint), 412 refetches the board, 404 redirects to
  `/projects` with the message. **No finding.**
- Keyboard + announcements (about 45 steps): pick up / move / drop / cancel into every column including empty Review / Done, blocked
  card, forbidden drop, reorder up / down, 25-card columns; live region read through a MutationObserver. Dialogs (score, assign, reassign,
  block, New task, Add task, Move to menu): focus on open, Escape, focus return. `prefers-reduced-motion` emulated (computed
  `transition-duration` 0s with reduce, 0.15s without).
- Visual: 7 screenshots vs the three Figma PNGs; grep of `web/src` for `#hex`, `rgb(`, `hsl(`, `oklch(`, `-[`: **zero hits** outside
  `globals.css` tokens. Contrast computed from the token values.
- Performance: throwaway project, 100 cards (25 per Backlog / ToDo / Doing / Review) seeded through the API, mouse and keyboard moves
  and reorders. Board load 153 ms; drop to optimistic card 28-36 ms; drop to settled board 115-154 ms; **0 long tasks, max frame 17-33 ms,
  no frame over 50 ms**. Project archived (`ArchiveProject`); 8 earlier throwaway projects from aborted probe runs also archived;
  nothing deleted.

Scope (b), (e): none. Scope (a): all F items are implemented or their deviation has a DECISION in status.md (N9); the findings below
are defects inside implemented items.

## Findings

| # | Severity | Area | Finding | Evidence | Suggested fix |
|---|---|---|---|---|---|
| 1 | high | a/b (F7) | After "Flag as blocked" succeeds, clearing the block opens the "Flag as blocked" dialog again, empty, with no user action. `BlockControl` keeps `open = true`: the cache update flips `task.blocked`, the component switches to the "Clear block" branch, the dialog and form unmount and the mutate-level `onSuccess: onClose` is dropped (same cause as the fixed `assign-dialog-stays-open`). Focus also falls to `<body>` after block (opener replaced). | Probe: block (reason "waiting") then "Clear block" -> `dialog[open]` count 1, focus in the Reason textarea; Escape -> focus `BODY`. e2e "block with a reason, then clear the block" passes because it never checks for a dialog afterwards. | Close the dialog in the hook's `onSuccess` / `onSettled` or reset `open` in an effect when `task.blocked` changes; render the dialog outside the `task.blocked` branch; send focus to the "Clear block" button. Add an assertion that no dialog is open after clear. |
| 2 | med | c (F10) | The "Move to..." menu (the non-drag alternative) is fixed-positioned below its button with no flip, so for cards in the lower half of the viewport the menu runs past the window: items (Done / Review) are unreachable by mouse, and the menu closes on any scroll so the page cannot be scrolled to reach them. | 1440x900, 5 Backlog cards: card 4 button y=761, menu bottom 975; card 5 y=841, menu bottom 1055 (viewport 900). The e2e `openMoveMenu` helper scrolls the card to the top first, which hides this. | Flip above the button (or clamp `top` to `innerHeight - menuHeight - 8`) and do not close on scroll of unrelated containers; add a test with a low card. |
| 3 | med | c (F2) | Drop announcement of a same-column reorder gives the wrong position (off by one). The handler lays the card out first, then dnd-kit calls the announcement, and `landingOf` reads the over card's index in the new layout. | Live region: card moved to top "Dropped ... in Backlog, position 2 of 3" while it landed at position 1; card moved down one "position 1 of 3" while it landed at position 2; 25-card column: last move "position 7", drop "position 6", card ended at index 6 (position 7). | Compute the drop announcement from the layout captured at `onDragOver` (or from `landingOf` before `setLayout`), not from `itemsRef` after `onDragEnd`; add an e2e that reads the live region. |
| 4 | med | d (F3, F10) | The valid-target highlight never shows: the "over a valid column" classes (`border-border-focus bg-bg-brand-subtle`) are added next to `border-transparent` and `bg-bg-subtle`, and the latter win in the generated CSS. F3 only the not-droppable side is visible. | Mid-drag over ToDo: class list contains all four; computed border `rgba(0,0,0,0)`, background `rgb(244,244,245)`; screenshot `board-drag.png` (committed) also shows no highlight. | Make the base classes exclusive (`valid && over ? "border-border-focus bg-bg-brand-subtle" : "border-transparent bg-bg-subtle"`); regenerate `board-drag.png`. |
| 5 | med | d/c | Score picker: the selected score is unreadable while the pointer is on it. `peer-hover:bg-bg-subtle` beats `peer-checked:bg-bg-brand`, leaving the white (`text-inverse`) digit on `#f4f4f5`. A mouse user sees their choice vanish right after the click. | After checking "5" with the pointer still over it: colour `rgb(255,255,255)`, background `rgb(244,244,245)`, contrast about 1.1:1; the committed `score-dialog.png` shows the faint "5". | Use `peer-not-checked:peer-hover:bg-bg-subtle`, or give `peer-checked:` hover a brand-hover background. |
| 6 | med | c/d | Contrast: (a) `text-text-muted` (#71717a) on the column background `bg-subtle` (#f4f4f5) is 4.40:1 (< 4.5) for "No tasks", the "+ Add task" label and the "Not an allowed move" reason; (b) the not-droppable column uses `opacity-50`, so the reason text that explains the refusal drops to about 1.9:1 and the dashed border to 1.3:1. | Contrast computed from `globals.css` tokens: muted / subtle 4.40, muted / surface 4.83; at 50 % opacity 1.89. | Use `text-secondary` (7.0:1) on `bg-subtle`, or darken `text-muted` slightly; dim only the cards, keep the reason at full opacity. |
| 7 | low | c (F2) | Announcement gaps: (a) a drop that opens the score or assign dialog says "Dropped X in Backlog, position 1 of 3" / "Dropped X in ToDo ..." although nothing moved yet; (b) moving back onto the original slot is silent (the "over itself" suppression); (c) choosing a disabled "Move to..." item does nothing and says nothing. | Live-region log of the keyboard walk (score and assign dialogs); `MoveMenu.choose` returns silently for `!result.ok`. | (a) announce "Choose a score for TP-n" instead; (b) announce "back in <column>, position n"; (c) `status.show` the refusal reason. |
| 8 | low | c | Focus is lost to `<body>` after "Save" of the title / description edit (the Edit button is re-created) and, mid keyboard drag, after the first cross-column arrow (the card remounts); the drop restores it, the save does not. | `document.activeElement` is `BODY` after Save and after ArrowRight into another column. | Focus the Edit button after a successful Save; keep or restore focus on the dragged link during the drag. |
| 9 | low | d | Deviations from Figma 15:293 / 2:45 not recorded as DECISIONs: every card carries a "Move to..." row (taller cards than the design), also on Done cards where all four targets are disabled; the drag hint is a two-line sentence at the right instead of the one-line "Space to pick up ...". The task edit form shows "Description" twice (heading and label). 04 / 05 (2:257 / 2:445) were NOT RUN (C1), so the detail and reassign dialog were judged only against F6 / F7: they meet them. | `board-idle.png`, `task-detail-edit.png` vs `board-hifi-15-293.png`. | Hide the menu on Done cards (nothing to offer) or show it on hover / focus-within; shorten the hint; drop the duplicate label. |
| 9b | low | test gap | The e2e suite has no case for rollback on 404 / network / 500 on the board, for announcement text, for the menu near the viewport bottom, or for `prefers-reduced-motion`; findings 1, 3, 4, 5 all pass the 98 tests. | Spec titles in `board.spec.ts`, `task-detail-edit.spec.ts`. | Add the probes of this review (scripts available on request) as specs. |

Counts: high 1, med 5, low 3 (9 rows; 9b is the test-gap note).
