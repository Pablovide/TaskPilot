# WS0 - Foundation: client write path, board logic, shared components (agent: Claude Code)

Task 3.3 of TaskPilot ("Kanban frontend: drag-and-drop board, API calls"). You build the foundation that WS1 (board drag and drop)
and WS2 (task detail writes) consume in parallel right after you: API write functions with ETag/If-Match, TanStack Query hooks with
the optimistic board move, pure board logic, and the shared code-only components. You build no screen. Work in the worktree Orca gave
you (branched from `feat/kanban-frontend`, which already has `@dnd-kit/core` 6.3.1, `@dnd-kit/sortable` 10.0.0,
`@dnd-kit/utilities` 3.2.2).

## You OWN (exclusive)

- `web/src/lib/api/**` (client.ts, tasks.ts, types.ts, problem.ts, new files), `web/src/lib/board/**` (new).
- `web/src/components/common/**` (new) and `web/src/components/ui/**` except `TaskCard.tsx`, `ColumnHeader.tsx` (WS1) and
  `Comment.tsx` (WS2) (C2). Only the import lines of `web/src/components/admin/**` (C7).
- `web/src/app/(app)/layout.tsx`, only to mount the StatusMessage provider (C8).
- `docs/design/components.md` rows, ADRs 0080 (and 0081 if you need it), `docs/orchestration/kanban-frontend/ws0-report.md`.

NOT yours: the board page, the task detail page, `web/src/components/board/**` (WS1), `web/src/components/task/**` (WS2),
`web/e2e/**` (WS3), the lead-only files listed below.

## Work

1. **Client (C3, C9).** Extend `request` in `lib/api/client.ts` without breaking existing callers: optional content type (for
   `application/merge-patch+json`), `If-Match` header, and a variant that returns `{ data, etag }`. Keep the 401 refresh/retry logic
   for every write. Add `versionFromEtag` / `etagFromVersion` (one place). Add request functions with the operationId in a trailing
   comment: `createTask` (CreateTask, project-scoped path from tasks.yaml), `updateTask` (UpdateTask, merge patch, If-Match),
   `moveTask` (MoveTask, `{ to, position?, score? }`, If-Match), `assignTask` (AssignTask: plain assign `{ assignee }` and reassign
   with `workingBranch` + `contextNote`; read the exact request schema and whether If-Match is required from tasks.yaml),
   `blockTask` / `unblockTask`, `addComment` (`replyTo` optional, no If-Match), `editComment` (task ETag as If-Match, ADR 0039),
   `listProjectMembers` (ListProjectMembers). Use the contract's exact paths, bodies, headers and response types; add the request
   and response types to `types.ts` with the schema names. `getTask` returns `Task & { etag: string }` (C3). A comment write bumps the
   task version (conventions section 6), so after AddComment/EditComment the task detail must be refetched before the next If-Match.
   `describeWriteError(err)` in `problem.ts` (C9): 412 -> the fixed F8 sentence "This task changed since you opened it. Review the
   latest version and try again."; 409 -> server `detail`; 404 -> not found; 400 -> field errors via `toProblemView`; a `TypeError`
   from fetch -> network with a retry hint.
2. **Pure board logic (C6), `lib/board/`:**
   - `transitions.ts`: the single client mirror of `TaskTransitions.ForDrag` (F3; read the C# file and match it exactly):
     `canDrop(card, to)` -> `{ ok: true, requires?: "score" | "assignee" } | { ok: false, reason }` with reasons usable in UI and
     announcements ("Done is final", "Blocked", "Not an allowed move"); blocked cards may only move backwards (ADR 0017); same
     column = reorder (allowed unless Done? decide from the domain: reordering inside Done is an UpdateTask of position; document it).
     Also `isForward(from, to)` and the column order.
   - `position.ts`: F5 fractional index `positionAt(neighbours, index)` with your documented top rule, and the 1e-9 exhausted case
     returning `null` (caller then omits position cross-column, or skips + refetches same-column).
   - `cache.ts`: pure `moveCardInBoard(board, taskId, toStatus, index, position)` returning a new `Board`, and
     `replaceCardVersion(board, taskId, version)`.
   - Self-check these with a scratch Node script outside the repo (C6); paste the cases and results in your report so WS3 can turn
     them into `e2e/logic.spec.ts`.
3. **Hooks (C4, C5), `lib/api/` (or `lib/board/hooks.ts`):** `boardKeys`, `projectKeys.members`, `invalidateTask` helper. `useMoveTask
   (projectId)`: one entry point for cross-column (MoveTask) and same-column (UpdateTask `{ position }`) moves, F5 optimistic flow
   (cancel board queries, snapshot, `moveCardInBoard`, restore on error, write the response version into the cache, invalidate board +
   that task's detail on settle), exposes which task ids are pending (F5 one in-flight move per card), and returns the error already
   mapped by `describeWriteError` so WS1 can show it. Never position on Done (F5). `useCreateTask`, `useUpdateTask`, `useAssignTask`,
   `useBlockTask`, `useUnblockTask`, `useAddComment`, `useEditComment` (all invalidate per F7 and update the task detail cache with the
   returned Task + etag where one is returned), `useProjectMembers(projectId)` (active members only, F6).
4. **Shared primitives move (C7)** in ONE commit: Dialog, ConfirmDialog, Select, FormMessage, QueryGate -> `components/common/`,
   update all imports, `npm run build` green, `components.md` updated.
5. **New code-only components (F10), `components/common/`:** `StatusMessage` provider + `useStatusMessage` + region (C8, mounted in
   `app/(app)/layout.tsx`); `ScorePicker` (radio group 1, 2, 3, 5, 8, 13, default none, arrow keys per WAI-ARIA radio group, labelled,
   F4); `AssigneePicker` (searchable list of active project members with Avatar and name, the AI Agent option visible but disabled
   with "Available in a later iteration", keyboard operable, F6; props: projectId, value, onChange, optional exclude current
   assignee). Tokens only, reduced motion respected for any transition. Add a section for them to `/dev/components`
   (`web/src/app/dev/components/page.tsx` is yours for that addition) if it is cheap. Add each to `docs/design/components.md` as
   "code-only, not in Figma".
6. **ADR 0080** (Accepted): client write path - ETag capture and If-Match from card version / task ETag, optimistic board move with
   snapshot rollback, error mapping, no client duplication of server rules beyond `transitions.ts` feedback. ADR 0081 only if the
   shared components move deserves its own record; otherwise state "0081 unused" in the report. Do not edit `docs/adr/README.md`
   (lead adds index rows).

## Acceptance

Lint, typecheck, build pass; zero raw colours / arbitrary values in your files; existing pages behave as before (board, detail, admin,
login); the report contains an **API for WS1/WS2** section: every exported function, hook and component with its signature and a
one-line usage note, the pure-logic cases + results, and the exact error/message behaviour. That section is binding for WS1/WS2.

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
