# WS3 - E2E + screenshots (agent: Claude Code)

Task 3.3 of TaskPilot. Write the Playwright coverage of F13 against the compose stack the lead started from the integrated branch
(WS0 + WS1 + WS2 merged into `feat/kanban-frontend`), and capture the screenshots. Work in the worktree Orca gave you (branched from the
integrated `feat/kanban-frontend`). The stack is already running at `http://localhost:3000` (web, proxies `/api/v1` to the Api) with
the CI login limit (`RateLimiting__Login__PermitLimit=200`) and was built from the same commit as your base. You may RUN Playwright
against it as often as you need; you never start, stop or rebuild compose (if the stack is down or stale, report it and stop that
part).

## Binding input

`docs/orchestration/kanban-frontend/ws0-report.md` (API, pure-logic cases), `ws1-report.md` (board selectors, how to drive mouse and
keyboard drags), `ws2-report.md` (detail selectors, API calls), the lead notes at the end of this brief, and the existing e2e helpers
(`web/e2e/support.ts`, `global-setup.ts`: sessions for admin, ada, grace, outsider; member password from `E2E_MEMBER_PASSWORD` or
`Seed__DemoPassword` - the lead exports both from the repo `.env` before dispatch; read `.env` yourself if they are not set, never
commit it or print secrets).

## You OWN (exclusive)

- `web/e2e/board.spec.ts`, `web/e2e/task-detail-edit.spec.ts`, `web/e2e/logic.spec.ts` (new), `web/e2e/support.ts` (additions;
  keep existing helpers' behaviour), `web/e2e/screens.spec.ts` (only expectations that legitimately changed: enabled New task, drag
  hint), `docs/orchestration/kanban-frontend/screens/**`.
- ADR 0085, `docs/orchestration/kanban-frontend/ws3-report.md`.

NOT yours: anything under `web/src/**` or `src/**`. If a test exposes a product bug, do not fix it: keep the test asserting the
contract behaviour, mark it `test.fixme` with a comment naming the finding, and list it under "Requests for changes outside owned
files" with the evidence (the lead fixes and un-fixmes).

## Work (F13)

1. `logic.spec.ts`: imports `web/src/lib/board/transitions.ts`, `position.ts`, `cache.ts` (pure modules, C6) and tests them without
   a page: every from/to pair against `TaskTransitions.ForDrag` (`src/TaskPilot.Domain.Contracts/Tasks/TaskItems/TaskTransitions.cs`)
   plus the blocked rule, the position cases (between, top, bottom, empty, exhausted gap), the cache move. If importing from
   `src/` is not feasible under the Playwright runner with the Next tsconfig, record the DECISION and cover them through UI E2E.
2. `board.spec.ts` (create data through the UI or the API in the seeded project the tests use; make tests independent of each other
   and of re-runs: unique titles with a timestamp): create a task -> drag Backlog->ToDo with score -> drag to Doing without
   assignee opens assign and continues -> Doing->Review -> Review->Done; invalid drop (Backlog->Done) sends NO request (assert with
   `page.on("request")`); reorder inside a column persists after reload; keyboard drag (focus, Space, arrows, Space) moves a card;
   "Move to..." menu works; blocked card cannot go forward but can go back; concurrent edit: move the card through the API first,
   then drag it in the UI -> rollback + message + fresh board; a member who loses access (outsider, or revoke a grant through the
   admin API in a throwaway project and restore nothing you did not create) gets the redirect to /projects with a message. Mouse
   drags with `page.mouse` (down, several moves, up), not `dragTo`, if it proves flaky.
3. `task-detail-edit.spec.ts`: edit title and description; 412 path (change the task through the API first, then Save: message,
   user's text kept, second Save succeeds); add comment, reply, edit own comment; another member's comment shows no Edit; assign to
   ada; reassign to grace with branch + note; block with reason, clear block.
4. Screenshots at 1440x900 to `docs/orchestration/kanban-frontend/screens/`: `board-idle.png`, `board-drag.png` (overlay +
   not-droppable columns), `score-dialog.png`, `new-task-dialog.png`, `task-detail-edit.png`, `reassign-dialog.png`,
   `task-blocked.png`. Produce them from a spec (screens.spec.ts or a dedicated describe), deterministic enough to re-run.
5. Run the WHOLE suite (smoke, screens, api-kanban, api-admin, admin + yours) twice in a row; both green. Then twice more for the
   new specs only to spot flakiness. Report counts and durations.
6. **ADR 0085** (Accepted): board E2E strategy (mouse/keyboard drag driving, request assertions, data isolation on a shared dev
   database, logic tests under the Playwright runner). Do not edit `docs/adr/README.md`.

## Acceptance

From `web/`: `npm run lint`, `npm run typecheck` pass (the e2e folder is type-checked if the tsconfig includes it; if not, say so);
the whole Playwright suite green twice; screenshots committed. Report: test counts per spec before/after, every flaky case seen and
how it was fixed, every product bug found (with evidence).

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

## Lead note before dispatch (integrated tree e894122: WS0 c684405, WS1 727df32, WS2 a1c9b6e)

- The compose stack runs from e894122 (`RateLimiting__Login__PermitLimit=200`), all 5 services healthy. The existing suite is 31/31
  on it (15.4 s), so nothing WS1/WS2 changed broke an old selector; `screens.spec.ts` still passes as is (change it only to cover
  the enabled "+ New task" and the drag hint).
- Selectors and drag driving: `ws1-report.md` and `ws2-report.md` are binding. WS1 found that dnd-kit swallows a click shortly after a
  pointer drag: wait for the dialog to be visible (and a short settle) before clicking inside it. Space picks a card up, Enter opens it
  (N9). Done cards are not draggable. The Backlog column has a "+ Add task" ghost button under its cards, plus "+ New task" in the
  header.
- WS2: Reply is offered on top-level comments only; one Edit button edits title and description together.
- Running Playwright rewrites `docs/orchestration/walking-skeleton/screens/*.png` and `users-rbac/screens/*.png` (screens.spec,
  admin.spec): do not commit those changes (`git restore` them); commit only `kanban-frontend/screens/**`.
- Data: the dev database is shared with earlier runs; create your own tasks with unique titles. For the access-revoked case use a
  throwaway project and team you create through the admin API (as api-admin.spec does); archive what you create, delete nothing.
