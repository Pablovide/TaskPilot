# WS0 - Foundation (agent: Claude Code)

Task 3.1 of TaskPilot (Kanban backend). You build everything WS1 (task commands) and WS2 (comments) need so they can run in parallel
after you: domain changes, the atomic concurrency port and its EF implementation, the shared write guard, the extra ports, the Api
If-Match helper and validation problem factory, the contract changes, the state-machine docs, and the test fakes. You do NOT
implement the command services or the controller actions (WS1/WS2 do).

Work in the worktree Orca gave you (branched from `feat/kanban-backend`); check `git branch --show-current` and name it in the report.

## You OWN (exclusive)

- `src/TaskPilot.Domain.Contracts/Tasks/**` and the `Common` errors/ports you need (`CommonErrors`, a concurrency error set,
  `Common/Primitives/IUnitOfWork.cs` if the port goes there, `Common/Results/ErrorType.cs` if you add a value).
- `src/TaskPilot.Domain.Contracts/Identity/Auth/IProjectAccessService.cs` (the extra method of A5) and
  `src/TaskPilot.Infrastructure.Impl/Identity/ProjectAccessService.cs`.
- Concurrency implementation: `src/TaskPilot.Infrastructure.Impl/Persistence/EfUnitOfWork.cs`,
  `Persistence/Repositories/Tasks/TaskItemRepository.cs`, `Persistence/Repositories/Projects/ProjectRepository.cs` (only if the
  CreateTask retry needs it), `Queries/TaskReadStore.cs` (single comment read, A5).
- `src/TaskPilot.Domain.Impl/Tasks/Commands/` shared pieces only: the write guard of A3 and the current-user input record (A5). Name
  them as you see fit (e.g. `TaskWriteGuard`, `CommandUser`). Register the guard in `AddDomain` if it is a service.
- `src/TaskPilot.Api/Http/**` (If-Match helper, 412/428/409 mapping in `ResultExtensions`, validation problem factory) and its
  registration line(s) in `Program.cs`; `src/TaskPilot.Api/Contracts/Tasks/UpdateTaskRequest.cs`, `MoveTaskRequest.cs`,
  `EditCommentRequest.cs` (merge-patch shape only), `CreateTaskRequest.cs`/`AddCommentRequest.cs` (only max-length attributes).
- `docs/api/**` (K6, K8, K13 contract changes, error table rows, re-bundle), `docs/architecture/state-machines/task-status.md`,
  `docs/domain/rule-coverage.md`, `docs/domain/domain-model.md` (only the new rules), ADRs 0069-0071.
- Tests: `src/TaskPilot.Domain.Tests/Tasks/**` (domain rules, errors), `src/TaskPilot.Domain.Tests/Tasks/Commands/Fakes/**`
  (fakes for WS1/WS2, see below), `src/TaskPilot.Api.Tests/Http/**`, `src/TaskPilot.Api.Tests/Infrastructure/**` (for the
  ProjectAccessService change).
- `docs/orchestration/kanban-backend/ws0-report.md`.

NOT yours: `TasksController`, `CommentsController`, the command services (WS1/WS2), anything in `web/`.

## Work

1. Domain (K6, K8, K11): `BoardDragCommand.PromoteManually`; `TaskTransitions.ForDrag(Backlog, ToDo)` -> `PromoteManually` (update
   the DECISION comments there); `TaskItem.PromoteManually(Score score, Actor by, DateTimeOffset now)` with the guards in K6 order
   (status Backlog else `InvalidTransition`; agent actor -> `Tasks.ManualPromotionRequiresHuman`; blocked -> `Tasks.Blocked`; sets
   Score, `MoveTo(ToDo)` raising `TaskStatusChanged`); `TaskItem.EditDetails(string? title, string? description, DateTimeOffset now)`
   (Done -> `TaskClosed`; title required, trimmed, <= 200 -> `Tasks.TitleRequired` / a new `Tasks.TitleTooLong`; description
   trimmed, null -> empty, max length your DECISION consistent with the `nvarchar(max)` column, new error if needed; UpdatedAt; no
   event unless domain-model.md already plans one). New errors: `Tasks.ManualPromotionRequiresHuman`, `Tasks.ScoreRequired`
   (Validation), a "score not allowed on this move" error (Validation, your name), the length errors, `Tasks.AssigneeNotAccessible`
   (Validation, A6), the concurrency errors of A1/A4. Each with a test in the style of `TaskErrorsTests` and a row in the error table
   of `docs/api/conventions.md` (and `ErrorCatalogTests` if it enumerates errors).
2. Concurrency port (K4, A3, A4): design it in Domain.Contracts and implement it in Infrastructure. Requirements: the service can read
   the loaded version of a task (to answer 412 before domain rules, A3.4); the service hands the expected version to persistence and
   EF uses it as the ORIGINAL value of the shadow `Version` property (`byte[]`, big-endian `long` as `TaskReadStore` reads it), so the
   UPDATE is conditional; `DbUpdateConcurrencyException` becomes a domain-level failure value (no EF type crosses the port; remove
   the old "not translated" DECISION in `EfUnitOfWork`); a way to discard tracked changes between retry attempts (A4). The same save
   path must also detect a concurrent change of the `Project` row when CreateTask bumps `NextTaskNumber` (its `Version` token is
   already a concurrency token: make sure the failure is translated the same way). Keep `IUnitOfWork.SaveChangesAsync` working for
   existing callers (seeder, auth). No migration should be needed (Version exists); if you believe one is, STOP that part and put it
   under Requests (migrations are lead-only).
3. Extra ports (A5): column max position; `CanUserAccessAsync` for another user (same rule; reuse code, do not duplicate the rule);
   `ITaskReadStore.GetCommentAsync` (null when task/comment missing or not visible).
4. Shared write guard (A3) in `Domain.Impl/Tasks/Commands/`: one method that, given task id, current user and an optional expected
   version, loads the task, checks access (404 `Tasks.NotFound`), archived project (409 `Projects.Archived`), and the expected version
   (412), returning the loaded task (and whatever the save step needs). Keep it the single place task 3.2 will extend with roles.
   Unit-test it with the fakes (each branch).
5. Fakes for WS1/WS2 in `src/TaskPilot.Domain.Tests/Tasks/Commands/Fakes/`: in-memory `ITaskItemRepository`, `IProjectRepository`,
   `IUserRepository`, `IRefinementRoundRepository`, `IProjectAccessService`, `ITaskReadStore`, `IUnitOfWork` (able to simulate a
   concurrency failure on the next N saves and to count saves/discards), a fixed `TimeProvider` (reuse an existing fake if
   `Identity/Auth/AuthFakes.cs` has one). Document their knobs in a short XML comment; WS1/WS2 must not edit them.
6. Api (K4, K11, A1, A2): an If-Match helper in `Api/Http` that parses the header into `long` (or a problem): missing -> 428
   `Concurrency.PreconditionRequired`, malformed -> 400 `Validation.Failed` (`errors["If-Match"]`); make the controllers' required
   `[FromHeader(Name = "If-Match")]` parameter NOT trigger the default 400 when missing (e.g. bind it as `string?` and validate in the
   helper, or a filter/attribute; keep the runtime OpenAPI parameter `required: true` through the existing operation transformer);
   provide the call shape WS1/WS2 will use (show it in your report). Map the concurrency failure codes to 412 / 409 in
   `ResultExtensions`. Register an `InvalidModelStateResponseFactory` in one place that returns the contract's validation problem
   (`Validation.Failed`, `errors`, `traceId`, `application/problem+json`, via `ProblemResponses`/`ProblemObjectResult`). Request DTOs:
   `UpdateTaskRequest` gets `title`, `description`, `position` as a JSON merge patch that distinguishes absent from null (your design,
   e.g. a small presence-tracking converter; the runtime OpenAPI schema must still show plain nullable properties), `MoveTaskRequest`
   gets `score` (int?), `EditCommentRequest` keeps `body` as merge patch. Position: reject NaN/Infinity/out-of-decimal-range (A10).
7. Contract docs (K6, K8, K13): `tasks.yaml` (UpdateTaskRequest fields and description, MoveTaskRequest `score` and its rules,
   Backlog->ToDo by drag, 428/412/409 examples, `Concurrency.Conflict` on CreateTask/AddComment), conventions error table,
   re-bundle with `npx @redocly/cli@latest bundle docs/api/openapi.yaml -o docs/api/dist/openapi.bundled.yaml` and
   `npx @redocly/cli@latest lint docs/api/openapi.yaml` 0 errors / 0 warnings. Do NOT edit `docs/api/coverage.md` rows for
   implementation status (the lead does it after WS1/WS2) - schema/rule text only.
8. State machine docs (K6): diagram + transition table + ForDrag matrix in `task-status.md`, `rule-coverage.md`.
9. ADRs (Accepted): 0069 manual Backlog -> ToDo promotion (supersedes 0015; do not edit 0015's file status - the lead updates the
   index; you may add a "Superseded by 0069" line to 0015's body), 0070 atomic optimistic concurrency port (implements 0039),
   0071 task details editing as merge patch + validation problem factory (or split as you see fit within 0069-0071).

## Acceptance

The three backend commands pass (0 warnings, format clean, all tests incl. the existing 897 + 37); redocly lint 0/0 and the bundle
committed; Domain.Tests cover PromoteManually (success, not Backlog, agent actor, blocked, event), EditDetails (success, Done, empty
title, too long, null description), ForDrag full matrix, the guard (every branch), the new errors; Api.Tests cover If-Match parsing
(missing, malformed, weak, list, valid), 412/428/409 mapping, the validation factory output shape. The report shows the exact API of
the guard, the port, the fakes and the If-Match helper so the lead can paste it into the WS1/WS2 briefs.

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
