# WS2 - Task detail writes (agent: Claude Code)

Task 3.3 of TaskPilot. Wire the task detail page (`web/src/app/(app)/projects/[projectId]/tasks/[taskId]/page.tsx`, screen 04) for
writes: edit title and description in place, comment composer, reply, edit own comment, assign / reassign to a human, flag as blocked /
clear block. Work in the worktree Orca gave you (branched from `feat/kanban-frontend` after WS0 was integrated). WS1 works on the board
in parallel; you never touch its files.

## Binding input: WS0

Read `docs/orchestration/kanban-frontend/ws0-report.md` first, section "API for WS1/WS2", plus the lead note at the end of this brief.
Use WS0's `useTask` (with `etag`), `useUpdateTask`, `useAssignTask`, `useBlockTask`, `useUnblockTask`, `useAddComment`,
`useEditComment`, `useProjectMembers`, `describeWriteError`, `useStatusMessage`, `Dialog`, `ConfirmDialog`, `FormMessage`,
`AssigneePicker` (`web/src/components/common/`). If something is missing, wrap it thinly in your folder and request the change.

## You OWN (exclusive)

- `web/src/app/(app)/projects/[projectId]/tasks/[taskId]/page.tsx`, `web/src/components/task/**` (new),
  `web/src/components/ui/Comment.tsx` (C2: backward compatible; `/dev/components` must keep rendering).
- ADR 0084, `docs/orchestration/kanban-frontend/ws2-report.md`.

## Work (F1, F6-F8, F10)

1. **Inline edit (F7):** "Edit" button -> title input + description textarea -> Save / Cancel; Escape cancels and returns focus to
   Edit. `useUpdateTask` merge patch with only the changed fields and `If-Match` = the task's `etag`. 412: refetch the task, KEEP the
   user's unsaved text in the inputs, show the F8 sentence inline (and/or status message); the user can Save again against the new
   ETag. Field errors (400) next to the field; title 1-200 (pre-validation only improves feedback).
2. **Comments (F7):** composer enabled (label, Submit; empty body disabled; AddComment, no If-Match). "Reply" on each top-level
   comment opens an inline composer and sends `replyTo`; replies render with one level of indentation (extend `Comment.tsx` if
   needed). "Edit" only on the current user's own HUMAN comments (current user id from `useAuth` / `lib/auth/AuthProvider.tsx`;
   never on agent comments, never on other members' comments): inline editor, EditComment with the task `etag` as If-Match (the
   comment add/edit bumps the task version, so WS0's hooks refetch the task; on 412 refetch and keep the text). Show "edited" when
   `editedAt` is set (existing behaviour, keep).
3. **Assign / reassign (F6, C1, C10):** in the assignee area: unassigned -> "Assign" opens a dialog with `AssigneePicker`
   (AssignTask `{ assignee: { kind: "Human", id } }`). Assigned to a human -> "Reassign" opens the reassign dialog (title
   "Reassign TP-n"): assignee picker (current assignee excluded or disabled), working branch (prefilled with `workingBranch` or the
   suggestion `tp-<number>-<slug-of-title>`, editable, label), context note (mandatory textarea), Cancel / Reassign; sends
   `workingBranch` and `contextNote` as the contract says. AI Agent option disabled with "Available in a later iteration". Assigned
   to the agent -> Reassign disabled with that note (backend answers 501). Read the exact AssignTask request schema and headers in
   `docs/api/modules/tasks.yaml`.
4. **Block (F7):** "Flag as blocked" -> dialog with a mandatory reason (label, BlockTask); a blocked task shows the reason and a
   "Clear block" button (UnblockTask; a ConfirmDialog is optional, your call). Blocked state visible with the existing Badge tones.
5. **Stays disabled (F1):** Link task, Upload, refinement, agent runs, AI Agent assignment: "Available in a later iteration"
   (existing LaterNote pattern). No delete for tasks or comments.
6. **Errors (F8):** every mutation error goes through `describeWriteError`; 404 (access revoked) -> `router.push("/projects")` with a
   status message; network -> retry hint. Dialogs: Escape closes and returns focus to the opener; the dialog stays open on errors.
7. Keep the read-only sections (details, reassignments, activity, comments list) and their texts working; existing selectors in
   `web/e2e/*.ts` keep working (C13).
8. **ADR 0084** (Accepted): task detail writes (in-place edit with ETag, 412 recovery keeping the user's text, comment edit rules,
   human-only assignment and the reassign dialog fields, block/unblock). Do not edit `docs/adr/README.md`.

## Acceptance

Lint, typecheck, build pass; zero raw colours / arbitrary values in your files. Report: every user-visible text, role and accessible
name WS3 will select on (buttons, dialog titles, field labels, messages), which API call each control makes (operationId + headers),
and every selector of the existing E2E suite you changed (C13). Optional self-test per C11.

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
