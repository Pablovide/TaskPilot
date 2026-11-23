# WS0 report - Foundation: client write path, board logic, shared components

Branch `Pablovide/feat-kanban-frontend-ws0`. Last code commit: see the final line of this file.

## Summary

Done: the write client (ETag, If-Match, merge patch), TanStack hooks with the optimistic board move, the pure board modules
(self-checked, 65/65), the shared primitives moved to `components/common/` in one commit, and the new code-only components
(`StatusMessage`, `ScorePicker`, `AssigneePicker`). ADR 0080 written (Accepted); ADR 0081 unused (the move is covered by 0080 and
`components.md`). Lint, typecheck and build pass. Figma: NOT RUN (C1, MCP not signed in). The E2E suite was not run (compose stack is
the lead's); existing pages are untouched except import lines and the (app) layout provider.

## Files

- `web/src/lib/api/client.ts` (execute/request/requestWithEtag, ETag helpers, all write functions), `types.ts`, `problem.ts`
  (`describeWriteError`), `tasks.ts` (keys, `invalidateTask`, `useProjectMembers`), new `taskMutations.ts` (all mutation hooks).
- `web/src/lib/board/transitions.ts`, `position.ts`, `cache.ts` (pure).
- `web/src/components/common/`: `Dialog`, `ConfirmDialog`, `Select`, `FormMessage`, `QueryGate` (moved with `git mv`),
  `StatusMessage`, `ScorePicker`, `AssigneePicker`. Admin files: import lines only.
- `web/src/app/(app)/layout.tsx` (provider mount), `web/src/app/dev/components/page.tsx` + `CodeOnlyDemos.tsx` (gallery section).
- `docs/design/components.md`, `docs/adr/0080-client-write-path-etag-and-optimistic-board-move.md`, this report.

## API for WS1/WS2 (binding)

Import paths: `@/lib/api/client`, `@/lib/api/taskMutations`, `@/lib/api/tasks`, `@/lib/api/problem`, `@/lib/api/types`,
`@/lib/board/{transitions,position,cache}`, `@/components/common/*`. `@/components/ui/index.ts` is unchanged.

### Request functions (`lib/api/client.ts`)

`ifMatch` is the raw ETag text, e.g. `"42"`; for a board card use `etagFromVersion(card.version)`. All task writes return
`Promise<TaskWithEtag>` (`Task & { etag: string }`).

| Function | Operation | Notes |
| --- | --- | --- |
| `getTask(taskId)` | GetTask | returns `TaskWithEtag` |
| `createTask(projectId, { title, description? })` | CreateTask | no If-Match |
| `updateTask(taskId, patch, ifMatch)` | UpdateTask | `patch: { title?, description?: string \| null, position?: number \| null }`, `application/merge-patch+json` |
| `moveTask(taskId, { to, position?, score? }, ifMatch)` | MoveTask | `score` only for Backlog -> ToDo |
| `assignTask(taskId, { assignee: { kind: "Human", userId }, workingBranch?, contextNote? }, ifMatch)` | AssignTask | If-Match is required. Contract Actor is `{ kind, userId }` (not `id`). First assignment: assignee only. Reassign: also `workingBranch` + `contextNote` |
| `blockTask(taskId, { reason }, ifMatch)` / `unblockTask(taskId, ifMatch)` | BlockTask / UnblockTask | unblock has no body |
| `addComment(taskId, { body, replyTo? })` | AddComment | no If-Match; returns `Comment` |
| `editComment(taskId, commentId, { body }, ifMatch)` | EditComment | ifMatch = the TASK etag; merge patch; returns `Comment` (no ETag header) |
| `listProjectMembers(projectId)` | ListProjectMembers | all pages, inactive included |
| `request`, `requestWithEtag`, `versionFromEtag(etag): number \| null`, `etagFromVersion(n): string` | helpers | |

Types added in `types.ts` (contract names): `CreateTaskRequest`, `UpdateTaskRequest`, `MoveTaskRequest`, `BlockTaskRequest`,
`AssignTaskRequest`, `HumanActor`, `AddCommentRequest`, `EditCommentRequest`, `ProjectMember`, `ProjectMemberPage`, `TaskScore`,
`TaskWithEtag`. Assign to the agent (202) is not exposed (F1).

### Keys and queries (`lib/api/tasks.ts`)

`taskKeys` (unchanged), `boardKeys.detail(projectId)` = `["board", projectId]`, `projectKeys.list`, `projectKeys.members(projectId)`,
`invalidateTask(qc, projectId, taskId)` (task, comments, activity, board; returns a promise), `useTask(id)` (data now has `etag`),
`useTaskComments`, `useTaskActivity`, `useProjectMembers(projectId)` (query of active members, `ProjectMember[]`).

### Hooks (`lib/api/taskMutations.ts`)

- `useMoveTask(projectId)` -> `{ move, pendingIds, error, clearError }`.
  `move({ taskId, to, index, score? }): boolean`. DECISION: it takes the task id and reads the card (status, version, neighbours)
  from the board cache, so the If-Match is always the freshest version. `index` is the landing index in the target column of the
  FULL unfiltered cached board, dragged card excluded (use `fullIndexFromVisible` when filters hide cards). `to === card.status`
  = reorder (UpdateTask `{ position }`). Returns `false` and sends nothing when: card unknown, card pending, `canDrop` refuses,
  dropped where it already is, or same-column gap exhausted (then it refetches the board). Optimistic: cache moved immediately,
  snapshot restored on error, response version written into the card, task detail cache set, task + activity invalidated, board
  invalidated when no other move is in flight. `pendingIds: ReadonlySet<string>`: those cards must be `aria-disabled` and not draggable.
  `error: (WriteError & { taskId }) | null` (already `describeWriteError`; cleared at the next `move`, or `clearError()`).
  For Backlog -> ToDo pass `score`. For ToDo -> Doing without assignee: call `useAssignTask` first, then `move` (the hook reads the
  version the assign wrote into the cache; `await mutateAsync` the assign before calling `move`).
- `useCreateTask(projectId)`: `mutate(body)`; success sets the detail cache, invalidates board and projects. Read the new task from
  the mutation result (`TaskWithEtag`) to focus its card.
- `useUpdateTask`, `useAssignTask`, `useBlockTask`, `useUnblockTask` `(projectId)`: `mutate({ taskId, etag?, patch | body | reason })`.
  `etag` falls back to the task-detail cache. Success writes task + etag into the detail cache and the card version, then
  invalidates per F7 (returns the promise, so `isPending` stays true until the refetch ends). A 412 also refetches.
- `useAddComment(projectId)`: `mutate({ taskId, body, replyTo? })`. `useEditComment(projectId)`: `mutate({ taskId, commentId, body, etag? })`.
  The mutation stays pending until the task was refetched; after it settles the task detail has the new ETag.
- All of them are TanStack mutations: `mutate`, `mutateAsync`, `isPending`, `error` (raw: pass to `describeWriteError`).

### Errors (`lib/api/problem.ts`)

`describeWriteError(err): { kind: "precondition" | "conflict" | "notFound" | "validation" | "network" | "other"; message; fieldErrors }`

| Input | kind | message |
| --- | --- | --- |
| 412 | precondition | "This task changed since you opened it. Review the latest version and try again." (`PRECONDITION_MESSAGE`) |
| 428 | other | same sentence |
| 409 | conflict | server `detail`, else `title` |
| 404 | notFound | "This task or project was not found, or you no longer have access to it." |
| 400 | validation | form message from `toProblemView`, else the first field message, else `detail`; `fieldErrors` = field (camelCase, as the server sends it, e.g. `title`, `assignee`, `contextNote`) -> first message |
| 403 | other | "You are not allowed to do this." |
| 429 | other | "Too many requests. Wait a moment and try again." |
| `TypeError` | network | "Could not reach the server. Check your connection and try again." |
| other | other | `detail` / `title`, else "Something went wrong. Try again." |

`toProblemView`, `isForbidden`, `NOT_ALLOWED` unchanged. On the board: on `error` show `error.message` through `useStatusMessage`
(tone `danger`, or `warning` for precondition); for `notFound` redirect to `/projects` with a message (F8). In edit forms keep the
user's text on `precondition`.

### Pure logic (`lib/board/*`, types only)

- `transitions.ts`: `COLUMN_ORDER`, `isForward(from, to)`, `canDrop(card: { status, blocked, assignee }, to): { ok: true; requires?: "score" | "assignee" } | { ok: false; reason }`,
  reasons `REASON_DONE` "Done is final", `REASON_BLOCKED` "Blocked", `REASON_NOT_ALLOWED` "Not an allowed move".
  Rules: Done is terminal (also same-column inside Done: refused, the server answers `Tasks.TaskClosed`); same column = reorder, ok,
  also for blocked cards; pair not in `ForDrag` = not allowed (so Backlog -> Done, ToDo -> Review, Doing -> ToDo); blocked + forward
  = "Blocked" (pair validity is checked first); `requires: "score"` for Backlog -> ToDo; `requires: "assignee"` for ToDo -> Doing
  when `assignee` is null.
- `position.ts`: `positionAt(neighbours: number[], index): number | null` (neighbours = other cards of the target column, ascending,
  dragged card excluded; rule: empty 1, bottom last + 1, between midpoint, top `first / 2` when `first > 0` else `first - 1`;
  null when closer than `MIN_GAP = 1e-9` to a neighbour). `fullIndexFromVisible(fullIds, visibleIds, visibleIndex)`.
- `cache.ts`: `moveCardInBoard(board, taskId, toStatus, index, position | null): Board` (new object, input untouched, unchanged
  columns keep identity, null position keeps the current one, unknown task returns the same board), `replaceCardVersion(board, taskId, version): Board`.

### Components (`components/common/`)

- `StatusMessageProvider` (already mounted in `(app)/layout.tsx`) and `useStatusMessage(): { show(text, { tone?: "info" | "success" | "warning" | "danger" }) }`. Throws outside the provider.
- `ScorePicker({ value: TaskScore | null, onChange(score), label?, hint?, error?, disabled?, className? })`; exports `SCORES`.
- `AssigneePicker({ projectId, value: userId | null, onChange(member: ProjectMember), excludeUserId?, label?, disabled?, className? })`;
  exports `AGENT_LATER_NOTE`. Must sit inside the QueryProvider (any (app) page). Reads `useProjectMembers`.
- `Dialog`, `DialogActions`, `ConfirmDialog`, `Select`, `FormMessage`, `QueryGate`: same API as before, new path
  `@/components/common/<Name>`.

## Decisions implemented

F3 (transitions table, one module), F4 (score picker, SCORES), F5 (position rule, optimistic flow, pending ids, Done without position),
F6 (active members, agent disabled), F7 (invalidate per `invalidateTask`, ETag from the response header), F8 (fixed 412 sentence, mapping),
F10 (tokens, common move, code-only list), C2, C3, C4, C5, C6, C7, C8, C9, C12 (0080 written, 0081 unused), C13 (see below).

## Tests added

None committed (C6). Self-check from a scratch script outside the repo with Node 26 type stripping, importing the three modules:
**65 checks, 65 passed**. WS3 can turn these into `e2e/logic.spec.ts`:

- `canDrop` for all 25 (from, to) pairs with an unblocked assigned card: allowed exactly Backlog>ToDo (`requires: "score"`), ToDo>Doing,
  Doing>Review, Review>Doing, Review>Done, ToDo/Doing/Review>Backlog (all `{ ok: true }`); same column `{ ok: true }`; every other pair
  `{ ok: false, reason: "Not an allowed move" }`; every pair from Done (incl. Done>Done) `{ ok: false, reason: "Done is final" }`.
- ToDo>Doing without assignee -> `{ ok: true, requires: "assignee" }`.
- Blocked: ToDo>Doing, Backlog>ToDo, Doing>Review, Review>Done -> `{ ok: false, reason: "Blocked" }`; Review>Doing, Doing>Backlog -> ok;
  Backlog>Done -> "Not an allowed move"; same-column reorder -> ok.
- `isForward`: (Backlog, ToDo) true; (Review, Doing) false; (Doing, Doing) false.
- `positionAt`: `([], 0)` 1; `([1,2,3], 3)` 4; `([5], 1)` 6; `([1,2], 1)` 1.5; `([1,4], 1)` 2.5; `([2,3], 0)` 1; `([0,1], 0)` -1;
  `([-3,1], 0)` -4; `([1,2], 99)` 3 (clamped); `([2,3], -5)` 1; `([1, 1+5e-10], 1)` null; `([1,1], 1)` null; `([1, 1+2e-9], 1)` a number;
  `([1e-9, 1], 0)` null; `([4e-9, 1], 0)` 2e-9.
- `fullIndexFromVisible`: `(["a","h","b","c"], ["a","b","c"], 1)` 2; `(["a","b","h"], ["a","b"], 2)` 3; `(["h","a"], ["a"], 0)` 1.
- `moveCardInBoard` on Backlog [a:1, b:2, c:3], ToDo [d:1]: move b to ToDo index 0 position 0.5 -> Backlog [a, c], ToDo [b:0.5 (status ToDo), d];
  input board unchanged; a to Backlog index 2 position 3.5 -> [b, c, a:3.5]; position null keeps position; index 99 clamped to the end;
  unknown id returns the same object; untouched columns keep identity.
- `replaceCardVersion(board, "b", 9)` sets version 9, leaves other cards, unknown id returns the same board.

## Verification

| Command (from `web/`) | Result |
| --- | --- |
| `npm ci` | OK (EBADENGINE warning: package wants Node 24, machine has 26) |
| `npm run lint` | pass |
| `npm run typecheck` | pass |
| `npm run build` | pass (all routes listed) |
| grep `#hex`, `rgb(`, `hsl(`, `-\[` in the files touched | 0 hits |
| scratch logic script | 65/65 |
| Playwright / compose / Figma | NOT RUN (compose is the lead's; Figma MCP not signed in, C1) |

The hooks, components and the real API round trip (ETag header through the Next proxy, 412 path) are compile-checked only; WS1/WS2/WS3 are
the first to exercise them against the stack.

## DECISION items

- `move()` takes `{ taskId, to, index, score? }` and reads the card from the cache, not a card object: the freshest version always
  goes in If-Match. Alternative rejected: pass the card (stale after a previous move/assign).
- Top-of-column rule: `first / 2` when `first > 0`, else `first - 1` (stays positive, one rule). Alternative rejected: always `first - 1`.
- Exhausted gap: cross-column omits position, same-column skips the request and refetches the board (F5 as written).
- Position of a Done move and a null position: the optimistic card keeps its position.
- Reordering inside Done is refused (`canDrop`), as the server refuses `Move` in Done.
- A missing response `ETag` becomes `""` and a missing If-Match becomes `""` (server: 428/400), so a proxy that strips ETag fails
  loudly instead of silently sending nothing.
- Board refetch after a move only when no other move is in flight (avoids clobbering a second optimistic move).
- `AssignTask` request uses the contract Actor `{ kind: "Human", userId }`; the task text said `id`.
- `AssigneePicker` hides nobody but `excludeUserId`; the agent row shows only while the search matches "ai agent".
- StatusMessage: max 3 messages, 8 s auto-dismiss, manual dismiss; useStatusMessage throws outside the provider.
- Gallery: `/dev/components` gets ScorePicker and StatusMessage demos (client file `CodeOnlyDemos.tsx`); AssigneePicker needs the API, not shown.
- ADR 0081 unused.

## C13 selectors

Nothing renamed. `useTask` data now also carries `etag` (additive). The board and detail pages were not edited.

## Requests for changes outside owned files

- WS1: the board page should read the board with `boardKeys.detail(projectId)` (same key as today). When using `useMoveTask`, the
  `index` passed must be counted in the full unfiltered column (use `fullIndexFromVisible`).
- None for lead-only files. (If the Next proxy strips the `ETag` response header, `getTask().etag` would be "": check in the first E2E run.)

## Commits

Branch `Pablovide/feat-kanban-frontend-ws0`: `4a07155` move primitives, `e3e9e34` write client + pure logic, hooks commit, components
commit `0398cba`, then the report commit (last commit: see `git log -1`).
