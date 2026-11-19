# Kanban frontend orchestration status (task 3.3)

Lead: Claude Code on `feat/kanban-frontend`. Resume with `/orchestration <phase>`. Pablo is not available: no question is asked, every
open point is a DECISION line below. Contract: `contract.md` (F1-F13 verbatim + lead amendments C1-C14).

## Environment

| Item | State |
|---|---|
| Baseline | `dotnet build TaskPilot.slnx -c Release` 0 warnings; `dotnet test` 1220 Domain + 147 Api = 1367 passed; web `lint` / `typecheck` / `build` pass; Playwright whole suite 31/31 (16.3 s) against compose (login limit 200) |
| Orca CLI | 1.4.261, runtime reachable |
| Docker | CLI 20.10.22, Compose v2; daemon was stopped, started by the lead (as 3.1 L4); server 20.10.22; all 5 services healthy |
| Toolchain | .NET SDK 10.0.301, Node v26.0.0 |
| Figma MCP | NOT RUN: only `authenticate` is exposed (no session); signing in needs Pablo's browser (C1). 04 `2:257` and 05 `2:445` not exported |
| Base | `feat/kanban-frontend` from `main` @ f4f982e |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (baseline, branch, dnd-kit, contract, status, 4 briefs) | done |
| 2 | Dispatch WS0; integrate; web checks | done: merged c684405; lint/typecheck/build pass; ETag through the proxy verified (N8) |
| 3 | Dispatch WS1 + WS2 in parallel; integrate WS1, then WS2 | done: WS1 727df32, WS2 a1c9b6e (N9) |
| 4 | Lead changes (F11 gaps, ADR index, overview.md write path, coverage.md UI note) | done: no F11 gap; f3ce2f3, e894122 |
| 5 | Dispatch WS3 against the compose stack; integrate | done: WS3 48d21e1; 2 findings fixed by the lead (N10); suite 98/98 twice |
| 6 | Cross-review (max 2 cycles) | cycle 1 done (9 findings: 1 high, 5 med, 3 low; 8 fixed, 1 partly accepted); no cycle 2 (N11) |
| 7 | Verification + final summary | pending |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| 0 | Claude Code | task_2f405681fed5 | ctx_dbc8e86df8ba | `~/orca/workspaces/TaskPilot/feat-kanban-frontend-ws0` (run_abd04012c1e4) |
| 1 | Claude Code | task_aee645cd0e86 | ctx_4ff63b2b7d9e | `~/orca/workspaces/TaskPilot/feat-kanban-frontend-ws1` |
| 2 | Claude Code | task_a905d245f40d | ctx_1d851b05a882 | `~/orca/workspaces/TaskPilot/feat-kanban-frontend-ws2` |
| 3 | Claude Code | task_71c96e657099 | ctx_9747a99a12c2 | `~/orca/workspaces/TaskPilot/feat-kanban-frontend-ws3` |
| review1 | Claude Code (read-only) | task_9680934450a3 | ctx_0c07507b803b | `~/orca/workspaces/TaskPilot/feat-kanban-frontend-review1` |

## DECISION lines (lead)

- DECISION N1 (F12): `@dnd-kit/core` 6.3.1, `@dnd-kit/sortable` 10.0.0, `@dnd-kit/utilities` 3.2.2 (latest stable, peer
  `react >=16.8`), exact pins like `next` (daa36c1); `npm audit --omit=dev` 0 vulnerabilities; `npm run build` passes. The blocked
  `unrs-resolver` postinstall warning is pre-existing (lint passes).
- DECISION N2 (C1): Figma MCP not signed in -> every Figma step NOT RUN; the four exports of phase 1 are NOT RUN too (2:45 and 15:293
  already exist in `docs/design/figma/`, 2:257 and 2:445 do not). Rejected: starting the OAuth flow (needs Pablo).
- DECISION N3 (C2): `components/ui/**` had no owner; WS0 owns it except TaskCard/ColumnHeader (WS1) and Comment (WS2), so the two
  parallel workstreams never edit the same file.
- DECISION N4 (C5, C10): the optimistic move and every write hook belong to WS0, so WS1 and WS2 build UI only; the board's assign
  step reuses WS0's picker + hook, never WS2's dialog.
- DECISION N5 (C8): WS0 owns `app/(app)/layout.tsx` to mount the status-message provider, so the F8 "redirect with a message" survives
  navigation without touching the projects page.
- DECISION N6 (C12): ADR ranges unchanged (0079 last taken): 0080-0081 WS0, 0082-0083 WS1, 0084 WS2, 0085 WS3.
- DECISION N7: Orca `worker-start` still has no permission flag (3.1 L7, 3.2 M7); briefs forbid prompting and `ask`; workers get a
  new top-level worktree each, based on `feat/kanban-frontend`, as in 3.2.
- Baseline run rewrote the 2.7/3.2 screenshots; restored with `git restore` (as 3.2).
- DECISION N8: WS0 integrated (c684405). Accepted all its DECISIONs: `move()` takes the task id and reads the freshest card version
  from the cache; top rule `first / 2` when `first > 0` else `first - 1`; exhausted gap per F5; no drop or reorder inside Done
  (server refuses `Move` in Done, `Tasks.TaskClosed`); a missing ETag becomes `""` so a stripped header fails loudly (428/400) instead
  of silently; the board refetches after a move only when no other move is in flight (F5 "onSettled invalidates" refined so a second
  optimistic move is not clobbered); AssignTask uses the contract Actor `{ kind, userId }` (the prompt's `id` loses, contract-first as
  3.2 M3); ADR 0081 unused. Lead live probe: `GetTask` via the Next proxy answers `ETag: "2018"` = the card `version` 2018.
- WS2 finished first (f196cce); merge held until WS1 is in (merge order WS1, WS2). No requests outside owned files.
- DECISION N9: WS1 integrated (727df32), then WS2 (a1c9b6e); no conflicts (disjoint files). Web lint/typecheck/build pass after each
  merge; zero raw colours / arbitrary values in board, task, common, lib and (app). Accepted WS1 DECISIONs, notably: Space picks a
  card up and Enter opens it (F10 says Space/Enter: Enter keeps the link's native activation, the keyboard drag stays complete with
  Space; rejected: a separate drag handle, one more tab stop per card); no "+" in the Backlog ColumnHeader because both board PNGs show
  "+ Add task" under the Backlog cards (built as a ghost button); refused columns stay droppable and announce the reason; the score
  dialog requires a score. Accepted WS2 DECISIONs: one Edit for title + description (one If-Match), emptied description sent as null,
  Reply only on top-level comments, Edit/Reassign on Done tasks shows the server 409 (no client state machine), no focus return after
  "Flag as blocked" (the opener is replaced by "Clear block": known minor gap, reviewed in phase 6).
- WS1 request applied: `docs/design/components.md` rows for MoveMenu, the board dialogs, drop-zone state, pending card (checked against
  the code). ADR index rows 0080, 0082, 0084 (0081, 0083 unused).
- Phase 4: no F11 backend gap reported by WS0-WS2, so no backend change; `overview.md` client write path and `coverage.md` web UI table
  done (f3ce2f3).
- DECISION N10: WS3 integrated (48d21e1): logic 44, board 10, task-detail-edit 7, screens 1 -> 7; suite 31 -> 98 tests. Its two product
  bugs were fixed by the lead (owner files of finished workers, small and local) and their `test.fixme` removed:
  `kbd-empty-column` (keyboard drag could not enter an empty column: `closestCorners` picked the card's own slot over the tall empty
  column; keyboard drags now use `rectIntersection`, pointer drags unchanged; a first version that also excluded the active card
  broke the pick-up announcement and crashed pointer drags between columns, caught by the suite and corrected, 32b868a) and
  `assign-dialog-stays-open` (dialog mode fixed when it opens, c5914aa). Observation `stale-untouched-field` also fixed (c5914aa):
  after a 412 refetch an untouched field follows the server and only touched fields are sent, so a second Save no longer reverts the
  other person's edit; the 412 test now asserts the other description survives. Rejected: keeping it as an observation (silent data
  loss). WS3 request applied: `RateLimiting__Refresh__PermitLimit` passthrough in compose (default 60 unchanged), CI e2e 600,
  `running-locally.md` (bdb4624); the helpers' 429 handling stays as a safety net. ADR index row 0085. Not changed: the projects list
  keeps a revoked project until its 30 s `staleTime` ends (WS3 minor; the redirect message already explains it).
- Lead verification after N10 (stack rebuilt with login 200 / refresh 600): web lint/typecheck/build pass; whole suite 98/98 twice in a
  row, 50.6 s each (WS3 runs at refresh 60 took 1.7 min of 429 waits); screenshots regenerated from the fixed tree (a15a9ca).
## Cross-review cycle 1 (`review1.md`, merged 485344c; reviewer ran 25 API probes, 10 rollback simulations with `page.route`, a full keyboard and dialog walk, reduced-motion emulation and a 100-card board: no long tasks, drop settles in about 150 ms; transitions table = `ForDrag` + `PromoteManually`; If-Match exactly where the contract requires it; every error path rolls back; no rule only client-side)

| # | Resolution |
|---|---|
| 1 high | fixed (d544f02): `BlockControl` renders one button that switches between "Flag as blocked" and "Clear block" with the dialog outside the branch, so the dialog closes through its own onSuccess, never reopens after "Clear block", and focus returns to the same button; e2e asserts no dialog after clear and the focus |
| 2 med | fixed (834b054): the "Move to..." menu is measured before paint and flips above its button (clamped to the viewport) when it would overflow; new e2e at 1440x460 asserts the menu fits and Done is in the viewport |
| 3 med | fixed (834b054): the drop announcement is decided in the drop handler from the final layout (dnd-kit calls the announcement after it), so the position is the real one; e2e reads "Dropped <key> in Review, position n of m" against the DOM order, and "position 1 of 1" for an empty column |
| 4 med | fixed (834b054): exclusive border/background classes per drop state; the valid column under the pointer shows the focus border and brand-subtle fill (screens.spec asserts a non-transparent border; `board-drag.png` regenerated) |
| 5 med | fixed (834b054): hover keeps a checked score on the brand fill (`peer-checked:peer-hover:bg-bg-brand-hover`, later and more specific than `peer-hover:bg-bg-subtle` in the generated CSS, checked); `score-dialog.png` shows the readable selection |
| 6 med | fixed (834b054): column texts ("No tasks", "+ Add task", refusal reason) use `text-secondary` (7.0:1 on `bg-subtle`); a refused column dims only its cards, so reason and dashed border keep full contrast. `text-muted` itself unchanged (4.83:1 on surfaces, used elsewhere) |
| 7 low | fixed (834b054): a drop that opens a dialog announces "<key>: choose a score / an assignee ..."; returning to the original slot announces "Back in <column>, position n of m" (only in the origin column: a first version also fired on the card's new slot in the target column, caught by the keyboard e2e); a refused menu item shows "<key> cannot move to <column>: <reason>." (e2e) |
| 8 low | fixed (d544f02): the Edit button regains focus after Save (the refocus effect waited for a connected button); e2e asserts it. Mid-keyboard-drag focus loss after a cross-column arrow: accepted, the drop restores focus to the card (asserted) and dnd-kit keeps the drag and announcements alive meanwhile |
| 9 low | partly fixed (834b054): no "Move to..." menu when every target is refused (Done cards, blocked Backlog cards), so those cards keep the design height. Accepted: the menu row on other cards (F10 requires a visible non-drag alternative per card; rejected: hover-only, invisible to touch and to sighted keyboard users before focus); the two-line drag hint (F1 asks for the keyboard wording too); the "Description" label in the edit form (it is the field's accessible name; the section heading is outside the form) |
| 9b test gap | partly closed by the e2e above (findings 1-8). Rollback on 404/network/500 stays covered by the reviewer's probes and the existing 412/404 e2e; reduced-motion not automated |

- DECISION N11: no review cycle 2. Why: every fix is local to one component and covered by an e2e assertion; the whole suite is 99/99
  twice in a row on the rebuilt stack (58.6 s / 58.0 s); cycle 1 found nothing in backend parity, If-Match placement, rollback or
  performance. Rejected: a second reviewer pass for localized UI fixes (same reasoning as 3.1 L19, 3.2 M17).
