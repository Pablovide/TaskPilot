# Task 3.3 contract - Kanban frontend: drag-and-drop board, API calls

Section 2 of the lead prompt, verbatim (F1-F13), followed by the lead amendments C1-C14 written in phase 1. Where an amendment and F
disagree, the amendment wins (it only settles what F leaves open or what the environment forces).

## Fixed decisions (F1-F13, verbatim)

F1  Scope. Board: drag and drop between columns and reordering inside a column, keyboard
    alternative, Backlog -> ToDo score dialog, New task, search/filters kept, drag hint text
    restored (it was omitted in 2.7 until drag existed). Task detail: edit title and description,
    add comment, reply, edit own comment, assign / reassign to a human, flag as blocked / clear
    block. Stays disabled with "Available in a later iteration": board Settings button (06 is not
    built), Link task, Upload (3.4), anything about the agent: assigning to the AI Agent,
    refinement, agent runs (3.6/3.7). Not built: real-time updates (SignalR, Should, phase 4),
    task or comment deletion (Won't).

F2  Drag and drop with dnd-kit (F12): one DndContext per board, a SortableContext per column,
    PointerSensor (small activation distance so a click still opens the task detail),
    TouchSensor, KeyboardSensor with sortableKeyboardCoordinates. DragOverlay renders the
    TaskCard `dragging` variant. Screen-reader announcements in plain English through dnd-kit's
    `accessibility.announcements` ("Picked up TP-12 in Backlog", "Moved to Doing, position 3 of
    5", "TP-12 cannot move from Backlog to Done", ...). Collision detection suitable for
    multi-container lists (closestCorners or a custom one; architect's call). Respect
    `prefers-reduced-motion`.

F3  Allowed moves. The client mirrors TaskTransitions.ForDrag only to give feedback while
    dragging: during a drag, columns that are not a valid target for the card are visually marked
    as not droppable (token-based style, plus text for screen readers); dropping there is a no-op
    with an announcement, no request. Valid pairs: Backlog->ToDo (needs score, F4), ToDo->Doing
    (needs an assignee; if none, the drop opens the assign dialog of F6 and continues with the
    move after a successful assignment, or cancels), Doing->Review, Review->Doing, Review->Done,
    ToDo/Doing/Review->Backlog. Done is terminal. A blocked card may only move backwards (ADR
    0017): forward targets are marked not droppable with the reason "Blocked". The server stays
    the authority: any 409 from MoveTask rolls back and shows the problem `detail`. Keep this
    table in ONE module (web/src/lib/board/transitions.ts) with unit-style tests (F13).

F4  Backlog -> ToDo. Dropping a Backlog card on ToDo opens a dialog to choose the score
    (1, 2, 3, 5, 8, 13, radio group, keyboard operable, default none); confirm sends MoveTask
    `{ to: "ToDo", position, score }`, cancel puts the card back. Copy explains that the analyst
    is optional (ADR 0069).

F5  Position and requests.
    - Fractional index computed on the client from the neighbours at the drop index: between two
      cards -> midpoint; at the top -> first - 1 (or 0.5 x first when first > 0, architect's
      call, consistent); at the bottom -> last + 1; empty column -> 1. If the midpoint can no
      longer be represented distinctly (gap below 1e-9) send no position for a cross-column move
      (server appends) or skip the request for a same-column reorder and refetch: DECISION
      documented; no client renumbering of other cards.
    - Cross-column drop -> MoveTask (POST tasks/{id}/moves) with `If-Match: "<card.version>"`.
      Same-column reorder -> UpdateTask (PATCH, application/merge-patch+json, `{ position }`) with
      If-Match. Dropping a card on Done ignores position (server keeps it, 3.1 review finding 2).
    - Optimistic update through TanStack Query: onMutate cancels board queries, snapshots, moves
      the card in the cache; onError restores the snapshot; onSettled invalidates the board and
      the task detail query of that task. The card's `version` in the cache is replaced by the
      ETag/`version` of the response so a second drag of the same card does not 412.
    - One in-flight move per card: while a card's move is pending it is not draggable
      (aria-disabled + visual state).

F6  Assignment (human only, as the backend in 3.1 K7). Assignee picker = ListProjectMembers of
    the task's project, active members only, with Avatar and name, searchable. No current
    assignee -> AssignTask `{ assignee: { kind: "Human", id } }`. Current assignee is another
    human -> a reassign dialog laid out after Figma 05 (`2:445`) without the agent-specific step:
    working branch (prefilled with the task's branch when it has one, else a suggested
    `tp-<number>-<slug-of-title>` that the user can edit) and a mandatory context note, sent as
    the contract's `workingBranch` and `contextNote`. The AI Agent option is shown in the picker as
    disabled with "Available in a later iteration". If the current assignee is the agent, the
    reassign action is disabled with the same note (backend answers 501).

F7  Task detail editing. Title and description edit in place (Edit button -> inputs -> Save /
    Cancel, Escape cancels), UpdateTask merge patch with If-Match from the task's ETag (keep the
    ETag from GetTask in the query data; read it from the response header). Comments: composer
    enabled (AddComment, no If-Match), Reply on each comment (replyTo, one level of indentation as
    the Comment component allows), Edit only on the current user's own human comments
    (EditComment with the task ETag as If-Match, ADR 0039); agent comments never editable. Block:
    "Flag as blocked" opens a dialog with a mandatory reason (BlockTask); a blocked task shows
    "Clear block" (UnblockTask). Every mutation invalidates task, comments, activity and board
    queries of that project.

F8  Errors and concurrency UX. Map problem+json with the existing toProblemView: field errors
    next to the field, `detail` as a form/inline message. 412 `Concurrency.PreconditionFailed`:
    refetch, keep the user's unsaved text in edit forms, show "This task changed since you opened
    it. Review the latest version and try again."; on the board: roll back, refetch, short
    non-blocking message. 409 transition/blocked errors: roll back + message with the server
    `detail`. 404 after a move (access revoked): redirect to the projects page with a message.
    Messages use an accessible live region (role="status"), one shared Toast/StatusMessage
    component built from tokens (code-only, F10). Network failure: roll back + retry hint.

F9  New task. "+ New task" in the board header (enabled) and a "+" in the Backlog ColumnHeader
    if Figma shows it there (follow 15:293 / 2:45). Dialog with title (required, 1-200) and
    description (optional); CreateTask; the new card appears at the end of Backlog and receives
    focus; the dialog stays open on validation errors. The board "Settings" button stays disabled.

F10 Look and feel. Tokens only (no raw colours, no arbitrary Tailwind values; a missing value is
    added to @theme with a DECISION), existing ui components with their Figma variants (TaskCard
    Default/Agent/Blocked/Dragging, ColumnHeader counts update live, Badge, Avatar, Button,
    Input, Tab). Reuse the 3.2 code-only primitives (Dialog, ConfirmDialog, Select, FormMessage);
    if they are needed outside admin, move them to web/src/components/common/ (one commit, imports
    updated, docs/design/components.md updated) instead of duplicating. New code-only components
    (score picker, assignee picker, toast, drop-zone state) are listed there as "code-only, not in
    Figma". Accessibility: semantic HTML, visible focus, labels, Escape closes dialogs and returns
    focus to the card or button that opened them, keyboard drag fully usable (Space/Enter to pick
    up, arrows to move, Space/Enter to drop, Escape to cancel), plus a per-card "Move to..." menu
    (ColumnHeader-independent) as a non-drag alternative that runs the same mutation (report NFR:
    keyboard alternative to drag and drop). Target 1440x900, must not break at 1280; columns
    scroll vertically inside the board when they overflow.

F11 Backend. No backend change is planned. If a workstream finds a real gap (a field missing from
    a DTO, an endpoint behaving against its contract), it records it under "Requests for changes
    outside owned files"; the lead implements it in phase 4 with unit tests, keeps contract and
    runtime in parity (re-bundle, regenerate the 3.2 JSON fixture, authorization parity test
    green) and writes an ADR. Never weaken a backend rule to make the UI easier.

F12 Packages: npm `@dnd-kit/core`, `@dnd-kit/sortable`, `@dnd-kit/utilities` (the stack named in
    the TFG report), latest stable compatible with React 19; the lead adds them in phase 1. If
    dnd-kit does not work with React 19 / Next 16 after reasonable effort, record FAILED and use
    `@dnd-kit/react` (the newer dnd-kit package) instead; no other drag library.

F13 Tests (no other new packages).
    - Pure logic tested without a browser: transitions table, position calculation, cache move
      helper. There is no unit-test runner in web/: put these tests in Playwright as a
      `logic.spec.ts` that imports the modules and runs without a page (Playwright test runner
      only), or, if that is not feasible with the Next tsconfig, cover them through UI E2E and
      record the DECISION.
    - UI E2E (web/e2e/board.spec.ts, compose stack, global-setup sessions): create a task ->
      drag Backlog->ToDo with score -> drag to Doing without assignee opens assign and continues ->
      Doing->Review -> Review->Done; invalid drop (Backlog->Done) sends no request; reorder inside
      a column persists after reload; keyboard drag (focus card, Space, arrows, Space) moves a
      card; "Move to..." menu works; blocked card cannot go forward but can go back; concurrent
      edit: move a card through the API in the background then drag it in the UI -> rollback +
      message + fresh board; member without access gets the redirect. Use mouse-based dragging
      with page.mouse (dnd-kit needs pointer events with movement), not dragTo if it proves flaky.
    - UI E2E (web/e2e/task-detail-edit.spec.ts): edit title and description; 412 path by changing
      the task through the API first; add comment, reply, edit own comment; another member's
      comment shows no Edit; assign to ada; reassign to grace with branch + note; block with
      reason, clear block.
    - Screenshots at 1440x900 to docs/orchestration/kanban-frontend/screens/: board idle, board
      mid-drag (overlay + not-droppable columns), score dialog, new task dialog, task detail in
      edit mode, reassign dialog, blocked task.
    - The whole existing suite (smoke, screens, api-kanban, api-admin, admin) stays green; update
      screens.spec.ts expectations only where the board header legitimately changed (enabled
      New task, drag hint).

## Lead amendments (C1-C14)

C1  Figma MCP. On this machine the Figma MCP exposes only `authenticate` (no session); signing in needs Pablo's browser, so every
    `get_design_context` / `get_screenshot` step is NOT RUN. Visual references instead: `docs/design/figma/board-hifi-15-293.png`,
    `board-lowfi-2-45.png`, `components-8-292.png`, `foundations-11-292.png`; `docs/ui-design-system.md`; `docs/design/components.md`;
    the existing screens (`docs/orchestration/walking-skeleton/screens/task-detail.png`, `users-rbac/screens/*.png` for dialogs).
    04 (`2:257`) and 05 (`2:445`) were never exported: the task detail keeps its current layout; the reassign dialog follows F6 + the
    3.2 Dialog primitive (title "Reassign TP-n", fields: assignee, working branch, context note; Cancel / Reassign). If a worker
    finds the Figma tools callable after all, it uses them and says so.

C2  Ownership of `web/src/components/ui/**` (no one owned it before): WS0 owns the folder and `ui/index.ts`, except `TaskCard.tsx`
    and `ColumnHeader.tsx` (WS1) and `Comment.tsx` (WS2). WS1/WS2 never edit `ui/index.ts`: import their files directly or ask.
    Changes to ui components stay backward compatible (the `/dev/components` gallery and other pages keep working).

C3  ETag capture (WS0, `web/src/lib/api/client.ts`). `request` gains an option to return the response `ETag` and to send a
    content type other than JSON (merge patch). `getTask` keeps returning the contract `Task` plus a client-only field
    `etag: string` (the raw header, e.g. `"42"`); every task write that returns a Task (UpdateTask, MoveTask, AssignTask,
    BlockTask, UnblockTask, CreateTask) also returns it with its `etag`. A helper `versionFromEtag` / `etagFromVersion` converts
    between the board card `version` (number) and the header text; both live in one place.

C4  Query keys (WS0). `boardKeys.detail(projectId)` = `["board", projectId]` (the key the board already uses, so nothing breaks);
    `taskKeys` unchanged; `projectKeys.members(projectId)` new. Invalidation helpers: `invalidateTask(qc, projectId, taskId)` =
    task, comments, activity, board of that project (F7).

C5  Mutations live in WS0 (`web/src/lib/api/**` for request functions and hooks, `web/src/lib/board/**` for pure logic). Hook
    names: `useMoveTask(projectId)` (optimistic, F5, handles MoveTask and the same-column UpdateTask `{ position }` reorder through
    one entry point `move({ task, to, index })` or equivalent), `useCreateTask`, `useUpdateTask`, `useAssignTask`, `useBlockTask`,
    `useUnblockTask`, `useAddComment`, `useEditComment`, `useProjectMembers(projectId)`. WS1/WS2 build UI only; if a hook is
    missing a capability they need, they add a thin wrapper in their own folder and request the change.

C6  Pure modules (`web/src/lib/board/transitions.ts`, `position.ts`, `cache.ts`) import nothing but types (relative `import type`
    from `../api/types`), no React, no Next, no `@/` runtime imports, so WS3's `e2e/logic.spec.ts` can import them under the
    Playwright runner. WS0 self-checks them with Node's built-in type stripping (`node --experimental-strip-types` or plain
    `node` on Node 26) from a scratch script outside the repo; no test file is committed by WS0.

C7  Shared primitives move (WS0, one commit): `Dialog`, `ConfirmDialog`, `Select`, `FormMessage`, `QueryGate` from
    `components/admin/` to `components/common/`; WS0 updates every import (the admin files' import lines are the only admin edits
    allowed). `TabBar`/`Table` stay in admin.

C8  StatusMessage/Toast (WS0): one provider + `useStatusMessage()` (`show(text, { tone })`), rendered in a `role="status"`
    `aria-live="polite"` region (danger tone may use `role="alert"`), mounted in `web/src/app/(app)/layout.tsx` (WS0 owns that file
    for this mount only) so a message survives `router.push` (F8: 404 after a move -> projects page with a message).

C9  Error mapping (WS0): `toProblemView` stays; WS0 adds `describeWriteError(err)` returning `{ kind: "precondition" | "conflict" |
    "notFound" | "validation" | "network" | "other", message, fieldErrors }` with the fixed F8 412 sentence, so WS1/WS2 word errors
    the same way.

C10 Assignment from the board (F3 ToDo->Doing without assignee): WS1 builds its own small dialog around WS0's `AssigneePicker`
    and `useAssignTask`; the move then uses the version returned by AssignTask (never the stale card version). WS2 builds the
    detail-page assign/reassign dialogs around the same picker.

C11 Self-tests by WS1/WS2 (optional, never required): the compose stack is owned by the lead. A worker may run its own build with
    `npx next start -p <31xx>` (`API_INTERNAL_URL=http://localhost:8080` is the default) against the running compose Api to try
    its UI with a throwaway Playwright script outside `web/e2e`; never start, stop or rebuild compose.

C12 ADR numbers (0079 is the last): 0080 WS0 client write path (ETag/If-Match, optimistic cache, error mapping); 0081 WS0 shared
    common components (or unused); 0082 WS1 board drag and drop with dnd-kit; 0083 WS1 spare; 0084 WS2 task detail writes;
    0085 WS3 board E2E strategy. Unused numbers are recorded as unused.

C13 Existing selectors: `web/e2e/*.ts` (smoke, screens, admin) use visible texts and roles (column regions named by status,
    "Search tasks", "+ New task", "Settings", the card links). Keep them or tell WS3 in your report exactly what changed.

C14 Commit messages: the `caveman-commit` skill, configured identity, no agent attribution, no `Co-Authored-By` (AGENTS.md wins over
    any tool default).
