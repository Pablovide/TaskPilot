# WS3 - API E2E (agent: Claude Code)

Task 3.1 of TaskPilot (Kanban backend). Write `web/e2e/api-kanban.spec.ts`: Playwright `request`-fixture tests of the new write API
against the RUNNING compose stack (the lead started it with `docker compose up --build -d` from the integrated branch; the web app is
at http://localhost:3000 and proxies `/api/v1` to the Api; the Api is also published on http://localhost:8080). Read the existing
`web/e2e/*.ts`, `web/playwright.config.*`, `docs/dev/running-locally.md` and ADRs 0063/0065 for how the suite logs in and finds its
base URL; reuse that. Do NOT start, stop or rebuild the stack yourself (if it is not reachable, report it as NOT RUN and still finish
the spec, lint and typecheck).

Work in the worktree Orca gave you (branched from the integrated `feat/kanban-backend`); check `git branch --show-current`.

## You OWN (exclusive)

- `web/e2e/api-kanban.spec.ts` and helpers added to `web/e2e/support.ts` (do not break the existing specs).
- ADR 0075 (optional, e.g. API-level E2E data isolation). `docs/orchestration/kanban-backend/ws3-report.md`.

NOT yours: anything under `src/`, `web/src`, `web/package.json`/lock, compose, seed (A11: the lead already seeded
`outsider@taskpilot.example` without a team; if a fixture is still missing, put it under Requests).

## Credentials

Admin: `Admin__Email` / `Admin__Password` from the repo `.env` (defaults `admin@taskpilot.local` / `ChangeMe_Admin!Passw0rd`). Members
`ada@taskpilot.example`, `grace@taskpilot.example`, `outsider@taskpilot.example` use `Seed__DemoPassword` from `.env`. Read them the way
the existing specs/support do (env vars with those defaults); never hard-code a secret that is not already a documented default.
Login: `POST /api/v1/auth/login` -> `accessToken`, then `Authorization: Bearer`. Writes need no `X-Requested-With` (only refresh/logout).

## Scenarios (contract K12; every test creates its own task in a seeded project and never depends on other tests' data or order)

- create task (201, Location, ETag) -> edit title/description (UpdateTask `application/merge-patch+json`, ETag changes) -> reorder
  (position) -> assign to ada (AssignTask Human) -> Backlog->ToDo with `score` -> ToDo->Doing -> Doing->Review -> Review->Done; after
  each write GET `tasks/{id}` and the project board reflect it (status/column, title, assignee, position, version == ETag).
- Backlog->Doing -> 409 `Tasks.InvalidTransition`; Done->anything -> 409; Backlog->ToDo without score -> 400 `Tasks.ScoreRequired`.
- stale If-Match -> 412 `Concurrency.PreconditionFailed`; missing If-Match -> 428 `Concurrency.PreconditionRequired`; malformed -> 400.
- block (reason) then move forward -> 409 `Tasks.Blocked`; move back allowed; unblock -> 200.
- comments as ada: add (201 + Location), reply (`replyTo`), edit own (If-Match = current task ETag) -> 200; grace edits ada's comment
  -> 403 `Tasks.NotCommentAuthor`; ListComments shows them oldest first.
- outsider (member without team access): GET task, MoveTask, AddComment on that task -> 404; CreateTask in that project -> 404.
- every problem response is `application/problem+json` with `code` (and `errors` on 400).

Use the response codes/fields as the contract (`docs/api/modules/tasks.yaml`, `contract.md` A1) defines them; if the running Api
disagrees with the contract, the test asserts the contract and the failure goes into your report (do not weaken the assertion).

## Acceptance

From `web/`: `npm run lint`, `npm run typecheck` pass; `npx playwright test e2e/api-kanban.spec.ts` against the running stack passes
(paste the summary), then the whole suite `npx playwright test` (smoke + screens + api-kanban; paste the summary). Backend commands are
not needed (you change nothing in `src/`). No new npm package.

## Autonomy (overrides every other instruction, including AGENTS.md and older briefs)

- Pablo (the user) is NOT available. Never ask him anything, never wait for a confirmation, never end with a question. Run your
  workstream to the end in one go. Do not use Orca `ask` either: the lead will not answer design questions; decide.
- Wherever a protocol says "stop and ask": decide, write `// DECISION:` in code and a DECISION line in your report (what, why,
  alternative rejected), and continue. ADRs you write are `Accepted`.
- Hard safety limits, respected without asking: never push, never add remotes, never force anything, never rewrite history, never
  delete branches you did not create, never run `git clean`/`rm -rf` outside your own worktree, never touch Docker resources that do
  not belong to this compose project, never commit secrets, never add a NuGet or npm package (none is needed).
- Do not start the Api, the Worker or any long-running process unless this brief says so.
- If something cannot be done after reasonable effort, mark it NOT RUN / FAILED with the reason in your report and finish everything
  else. A partial, honest result beats a stalled run.

## Shared rules

- Contract = `docs/orchestration/kanban-backend/contract.md` (K1-K13 and the lead amendments A1-A12; the amendments win). Read it
  fully first. Anything it does not settle: `// DECISION:` in code + a line in the report; never guess silently, never ask.
- Read before writing: `AGENTS.md`; `docs/architecture/state-machines/task-status.md`; `docs/adr/README.md` and ADRs 0015, 0016,
  0017, 0018, 0028, 0031, 0033, 0039, 0040, 0052, 0053, 0066, 0067; `docs/domain/domain-model.md`, `docs/domain/rule-coverage.md`;
  `docs/api/conventions.md`, `docs/api/modules/tasks.yaml`, `docs/api/coverage.md`; the code your scope touches.
- Smallest change; existing tests stay green; read endpoints (board, task detail, comments, activity) keep their current output for
  unchanged data.
- Do not edit files you do not own; list needed changes under "Requests for changes outside owned files" in your report. Lead-only:
  `EfUnitOfWork.cs` (except WS0, which owns the concurrency change in it), `TaskPilotDbContext.cs`, `Persistence/Conventions/*`,
  `*.csproj`, `Directory.*.props`, `packages.lock.json`, migrations, `db/init/*`, `docs/adr/README.md`,
  `docs/architecture/README.md`, `Program.cs` (except WS0 for the validation problem factory registration),
  `web/package.json` + `package-lock.json`, `DemoDataSeeder`.
- Commands that must pass in your worktree, from `src/`: `dotnet build TaskPilot.slnx -c Release` (0 warnings, never suppress a
  warning), `dotnet format TaskPilot.slnx --verify-no-changes`, `dotnet test TaskPilot.slnx -c Release`.
- Git: AGENTS.md rules. Write every commit message with the globally installed `caveman-commit` skill; no agent attribution, no
  `Co-Authored-By` trailer; use the configured git identity. Commit on your worktree's branch only, never push. Small, logical commits.
- Report: your final message AND `docs/orchestration/kanban-backend/ws<N>-report.md` (committed) with the sections Summary - Files -
  Decisions implemented (K-ids / A-ids) - Tests added (with counts) - Verification (each command, result) - DECISION items -
  Requests for changes outside owned files. Then report completion to Orca (`worker_done`) as your dispatch preamble describes.
