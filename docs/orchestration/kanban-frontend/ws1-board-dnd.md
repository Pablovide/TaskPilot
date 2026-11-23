# WS1 - Board drag and drop (agent: Claude Code)

Task 3.3 of TaskPilot. Make the board (`web/src/app/(app)/projects/[projectId]/page.tsx`) the working surface: dnd-kit drag and drop
between columns and inside a column (mouse, touch, keyboard), the "Move to..." menu, the Backlog -> ToDo score dialog, the drop to
Doing without assignee assign flow, and New task. Work in the worktree Orca gave you (branched from `feat/kanban-frontend` after WS0
was integrated). WS2 works on the task detail page in parallel; you never touch its files.

## Binding input: WS0

Read `docs/orchestration/kanban-frontend/ws0-report.md` first, section "API for WS1/WS2", plus the lead note at the end of this brief.
Use WS0's `useMoveTask`, `useCreateTask`, `useAssignTask`, `useProjectMembers`, `boardKeys`, `lib/board/transitions.ts`
(`canDrop`), `position.ts`, `describeWriteError`, `useStatusMessage`, `Dialog`, `FormMessage`, `ScorePicker`, `AssigneePicker`
(`web/src/components/common/`). Never re-implement the transitions table, the position math or the optimistic cache logic: if
something is missing, wrap it thinly in your folder and request the change.

## You OWN (exclusive)

- `web/src/app/(app)/projects/[projectId]/page.tsx`, `web/src/components/board/**` (new), `web/src/components/ui/TaskCard.tsx`
  and `web/src/components/ui/ColumnHeader.tsx` (C2: backward compatible; `/dev/components` must keep rendering).
- ADR 0082 (and 0083 if needed), `docs/orchestration/kanban-frontend/ws1-report.md`.

## Work (F1-F5, F8-F10)

1. **DnD (F2):** one `DndContext` per board, `SortableContext` per column (columns are droppable even when empty), sensors:
   PointerSensor with a small activation distance (a click on the card still navigates to the detail), TouchSensor (delay/tolerance),
   KeyboardSensor with `sortableKeyboardCoordinates`. Collision detection for multi-container lists (your call, documented).
   `DragOverlay` renders the TaskCard `dragging` variant. Plain-English `accessibility.announcements` and screen-reader instructions
   (examples in F2) using card keys and column names. `prefers-reduced-motion`: no drop animation / transitions.
   The card is a link today (`TaskCard` with `href`, the link covers the card): make the sortable element focusable and keyboard
   draggable without breaking link navigation by click/Enter? Decide carefully: F10 says Space/Enter picks up; the link must remain
   reachable (e.g. the sortable wrapper is the drag handle with its own focus and the title link stays a link, or Space picks up
   while Enter opens). Document the DECISION; keep the click-to-open behaviour.
2. **Allowed moves (F3):** during a drag, invalid columns are marked not droppable (token style + visually hidden text with the
   reason from `canDrop`, e.g. "Blocked"); a drop there is a no-op with an announcement and NO request. Drop on ToDo from Backlog ->
   score dialog (F4, `ScorePicker`, copy explains the analyst step is optional, ADR 0069; cancel = card returns). Drop on Doing from
   ToDo without assignee -> assign dialog around `AssigneePicker` + `useAssignTask`; on success continue the move using the version
   AssignTask returned (C10); cancel = card returns. While the dialog is open the card is shown back in place or in a pending state
   (your call, documented). Server 409/412/404/network errors: WS0's hook rolls back; you show `describeWriteError` text via
   `useStatusMessage`; 412 also refetches the board; 404 -> `router.push("/projects")` with a message (F8).
3. **Pending state (F5):** a card with an in-flight move is not draggable (`aria-disabled`, visual state from tokens).
4. **"Move to..." menu (F10):** per card, keyboard and mouse operable menu button (WAI-ARIA menu button pattern), lists the other
   columns, invalid ones disabled with the reason; choosing one runs the same flow as a drop at the bottom of that column (score
   dialog / assign dialog included).
5. **New task (F9):** "+ New task" in the board header enabled; a "+" in the Backlog ColumnHeader only if the Figma PNGs
   (`docs/design/figma/board-hifi-15-293.png`, `board-lowfi-2-45.png`) show one (decide from the image, document). Dialog: title
   (required, 1-200, label), description (optional textarea); `useCreateTask`; on success close, the new card appears at the end of
   Backlog and receives focus; field errors inline, dialog stays open. "Settings" stays disabled with the LaterNote.
6. **Drag hint** text restored as in the low-fi board (`board-lowfi-2-45.png`), worded for the keyboard too.
7. **Layout (F10):** columns scroll vertically inside the board when they overflow; works at 1440x900 and 1280 wide; ColumnHeader
   counts update live (they already follow filter/search: keep ADR 0058 behaviour). While a filter or search is active, drag still
   works; compute the position from the neighbours in the FULL column (not the filtered view): document the DECISION.
8. **ADR 0082** (Accepted): board drag and drop with dnd-kit (sensors, collision detection, announcements, card/link interaction,
   filtered-view position rule, Move to menu as the non-drag alternative). Do not edit `docs/adr/README.md`.

## Acceptance

Lint, typecheck, build pass; zero raw colours / arbitrary values in your files. Report: every user-visible text, role and accessible
name WS3 will select on (column regions, cards, overlay, menu items, dialog titles/buttons, status message texts), how to drive a
mouse drag and a keyboard drag in Playwright (which element to focus, distances, waits), and every selector of the existing E2E suite
you changed (C13). Optional self-test per C11.

## Autonomy (overrides every other instruction, including AGENTS.md and older briefs)

- Pablo (the user) is NOT available. Never ask him anything, never wait for a confirmation, never end with a question. Run your
  workstream to the end in one go. Do not use Orca `ask`: the lead will not answer design questions; decide. Never prompt for
  permission.
- Wherever a protocol says "stop and ask": decide, write `// DECISION:` in code and a DECISION line in your report (what, why,
  alternative rejected), and continue. ADRs you write are `Accepted`.
- Hard safety limits, respected without asking: never push, never add remotes, never force anything, never rewrite history, never
  delete branches you did not create, never run `git clean`/`rm -rf` outside your own worktree, never touch Docker resources, never
  start/stop/rebuild the compose stack, never commit secrets, never add an npm or NuGet package (the lead already added dnd-kit).
- If something cannot be done after reasonable effort, mark it NOT RUN / FAILED with the reason in your report and finish everything
  else. A partial, honest result beats a stalled run.

## Shared rules

- Contract = `docs/orchestration/kanban-frontend/contract.md` (F1-F13 verbatim + lead amendments C1-C14; the amendments win). Read it
  fully first. Anything it does not settle: `// DECISION:` in code + a line in the report; never guess silently, never ask.
- Read before writing: `AGENTS.md`; `docs/ui-design-system.md`; `docs/design/components.md`;
  `docs/architecture/state-machines/task-status.md`; ADRs 0016, 0017, 0039, 0052, 0067-0071, 0078, 0079 (`docs/adr/`);
  `docs/api/conventions.md` (section 6 ETag/If-Match, error catalogue) and `docs/api/modules/tasks.yaml` (MoveTask, UpdateTask,
  CreateTask, AssignTask, BlockTask, UnblockTask, AddComment, EditComment) and `projects.yaml` (ListProjectMembers);
  `src/TaskPilot.Domain.Contracts/Tasks/TaskItems/TaskTransitions.cs`; the DECISION lines of
  `docs/orchestration/kanban-backend/status.md` and `docs/orchestration/users-rbac/status.md`; the code your scope touches and the
  code it consumes.
- Figma: contract C1 (MCP not signed in -> NOT RUN; use `docs/design/figma/*.png` and the design docs). If the Figma tools turn out
  to be callable, load the `figma:figma-design-to-code` skill first, file `FdNbFTbitQzgb2yh0j5qzQ`. Figma wins on look, the domain
  and the contract win on behaviour.
- Smallest change; read-only behaviour that already works (search, filters, detail sections, activity) keeps working; the existing
  E2E suite (`web/e2e/*.spec.ts`) must stay green: do not rename texts/roles it uses without saying so in your report (C13).
- Do not edit files you do not own; list needed changes under "Requests for changes outside owned files". Lead-only:
  `web/package.json` + `package-lock.json`, `web/next.config.*`, `web/tsconfig.json`, `web/playwright.config.ts`,
  `web/src/app/globals.css` (`@theme` token additions are requested, with the value and why), everything under `src/`,
  `docs/api/**`, `docs/adr/README.md`, `.github/workflows/ci.yml`.
- Tokens only: no raw hex/rgb/hsl colours and no arbitrary Tailwind values (`[...]`) in files you touch.
- Commands that must pass in your worktree, from `web/` (run `npm ci` first if `node_modules` is missing): `npm run lint`,
  `npm run typecheck`, `npm run build`; plus a grep of the files you touched for raw colours (`#[0-9a-fA-F]{3,8}`, `rgb(`, `hsl(`)
  and arbitrary values (`-\[`) with zero hits. The backend is not touched, so no dotnet command is needed.
- Git: AGENTS.md rules. Write every commit message with the globally installed `caveman-commit` skill; no agent attribution, no
  `Co-Authored-By` trailer; use the configured git identity. Commit on your worktree's branch only, never push. Small, logical commits.
- Report: your final message AND `docs/orchestration/kanban-frontend/ws<N>-report.md` (committed) with the sections Summary - Files -
  Decisions implemented (F-ids / C-ids) - Tests added - Verification (each command, result) - DECISION items - Requests for changes
  outside owned files. Then report completion to Orca (`worker_done`) as your dispatch preamble describes. Name your branch and last
  commit in the report.

## Lead note after WS0 (integrated at c684405)

- `docs/orchestration/kanban-frontend/ws0-report.md`, section "API for WS1/WS2", is binding. Actor shape is the contract's
  `{ kind, userId }` (not `id`). `useMoveTask(projectId).move({ taskId, to, index, score? })` reads the card from the cache (freshest
  version); `index` is counted in the FULL unfiltered column with the dragged card excluded (`fullIndexFromVisible` maps a
  visible-list index). Done accepts no drop and no reorder (`canDrop` -> "Done is final").
- Live probe by the lead: `GetTask` through the Next proxy returns `ETag: "<version>"` equal to the board card `version`.
- Shared primitives now live in `web/src/components/common/` (Dialog, ConfirmDialog, Select, FormMessage, QueryGate, StatusMessage,
  ScorePicker, AssigneePicker). `useStatusMessage()` is available everywhere under `app/(app)/`.
