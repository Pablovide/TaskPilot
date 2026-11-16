# WS1 - Task commands (agent: Claude Code)

Task 3.1 of TaskPilot (Kanban backend). Implement the task write operations end to end through a Domain.Impl command service and
thin controller actions: CreateTask, UpdateTask, MoveTask, PromoteTask, BlockTask, UnblockTask, AssignTask (human only).
WS2 implements comments in parallel; WS0 (already merged into your base) built the domain changes, the concurrency port, the shared
write guard, the extra ports, the fakes and the Api If-Match helper. Read `docs/orchestration/kanban-backend/ws0-report.md` for their
exact API and USE them; do not re-implement them.

Work in the worktree Orca gave you (branched from the integrated `feat/kanban-backend`); check `git branch --show-current` and name it
in the report.

## You OWN (exclusive)

- `src/TaskPilot.Domain.Impl/Tasks/Commands/**` EXCEPT WS0's shared files (guard, current-user record) and WS2's comment service:
  your service(s), e.g. `TaskCommands.cs` (+ small input records). One line registering your service in
  `src/TaskPilot.Domain.Impl/DomainServiceCollectionExtensions.cs` (`AddDomain`) and its assertion in
  `DomainServiceCollectionExtensionsTests` if that test enumerates registrations (WS2 adds its own line; the lead resolves the trivial
  merge).
- `src/TaskPilot.Api/Controllers/Tasks/TasksController.cs` (the seven actions; `GetTask` unchanged) and, if needed, mapping helpers in
  `src/TaskPilot.Api/Contracts/Tasks/` that are not request DTOs WS0 owns.
- Tests: `src/TaskPilot.Domain.Tests/Tasks/Commands/` for your service (not the `Fakes/` folder), `src/TaskPilot.Api.Tests/` only
  for new files about your controller if useful.
- ADRs 0072-0073 if you make a decision worth one (e.g. MoveTask position/score handling, AssignTask agent 501 boundary). Optional.
- `docs/orchestration/kanban-backend/ws1-report.md`.

NOT yours: WS0 files (Domain.Contracts, Infrastructure, Api/Http, request DTOs, Fakes, docs/api), `CommentsController`, `web/`.

## Work (contract K1-K7, K9, K11, A1-A10)

Every operation follows the A3 order through WS0's guard and returns the TaskDto re-read through `ITaskReadStore` with
`ETag: "<version>"` (K2). Actor = `Actor.Human(currentUser.UserId)` (A8); `now` from `TimeProvider`.

1. CreateTask (`POST projects/{projectId}/tasks`, no If-Match): project missing or not accessible -> 404 `Projects.NotFound`;
   `Project.ReserveTaskNumber()` (archived -> 409 `Projects.Archived`); `TaskItem.Create` at the end of Backlog (K5: max Backlog
   position + 1, or 1); add task + update project in ONE save; on a concurrency failure discard and retry from scratch, up to 3
   attempts, then 409 `Concurrency.Conflict` (A3.6). 201 + `Location` (`tasks/{taskId}` under `/api/v1`, same style other 201s use)
   + ETag + TaskDto.
2. UpdateTask (merge patch, If-Match): `title`/`description` -> `TaskItem.EditDetails` (K8: absent = unchanged; `description: null`
   = empty; `title: null` = 400), `position` -> `TaskItem.Move` (A10); empty patch -> 400 `Validation.Failed`. Apply both in one save
   when both are present (DECISION: order and atomicity).
3. MoveTask (If-Match): `TaskTransitions.ForDrag(from, to)` -> invalid (incl. same column, A7) -> 409 `Tasks.InvalidTransition`;
   switch on the command; `PromoteManually` needs `score` (missing -> 400 `Tasks.ScoreRequired`; invalid -> 400 `Common.ScoreInvalid`
   via `Score.Create`); `score` on any other move -> 400 (WS0's error). Then position: provided -> `Move(position)`; absent -> append
   at the end of the target column (max + 1, or 1) (K5).
4. PromoteTask (If-Match): load the `RefinementRound` by id; missing or round of another task -> the domain's errors
   (`RoundMismatch` / not found, your DECISION on the code); `ToReadyRefinement()`; `PromoteToToDo(ready, human, now)`. Task already
   out of Backlog -> 409 `InvalidTransition` (K6, no special case). Unit-test only (needs Ready rounds, task 3.6).
5. BlockTask / UnblockTask (If-Match): `FlagBlocked(reason, human, now)` / `ClearBlock(human, now)`; domain errors as they are (K9).
6. AssignTask (If-Match), K7 + A6: assignee kind Agent, or current assignee is the agent -> keep the 501 `Common.NotImplemented`
   problem with detail "Agent hand-over arrives with task 3.7" (the controller decides from the request kind; the service decides
   from the current assignee - DECISION where, but the answer must be 501 problem+json in both cases); Human: user exists, is active,
   `CanUserAccessAsync` -> else 400 `Tasks.AssigneeNotAccessible`; no current assignee -> `Assign`; another human -> `Reassign` with
   `contextNote` and `workingBranch` (`BranchName.Create`; invalid -> its domain error) and no instruction; same assignee -> 409
   `Tasks.SameAssignee`. 200 + TaskDto + ETag (the 202 path stays for task 3.7).
7. Controllers: thin (bind -> If-Match helper -> service -> `ToActionResult` -> ETag/Location). Remove `501` from
   `ProducesResponseType` of CreateTask, UpdateTask, MoveTask, PromoteTask, BlockTask, UnblockTask; KEEP it on AssignTask. Keep the
   routes, names, parameters and status codes of the contract (the lead re-runs the runtime-vs-contract parity check).

## Acceptance

The three backend commands pass. Unit tests for EVERY service method: success + each error branch (not found, no access, archived,
412 pre-check, 412 on save, CreateTask retry then success, CreateTask 3 failures -> 409, invalid transition, blocked forward move
refused / backward allowed, Done terminal, StartDoing without assignee, score required / invalid / not allowed, position append and
explicit, EditDetails validation, assign / reassign / same / not accessible / agent 501, block/unblock errors, PromoteTask
mismatch/success) against WS0's fakes. Report lists every DECISION and any request (e.g. a fake knob WS0 did not provide - in that
case write a local fake in your test folder instead of editing WS0's, and say so).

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

## Lead note after WS0 (integrated at dccc9eb)

- WS0's exact API ("Exact API for the WS1/WS2 briefs" in `ws0-report.md`) is binding: inject `TaskWriteGuard` and
  `IOptimisticUnitOfWork`, take `CommandUser`, use `RunAppendOnlyAsync` for the append-only retries, `ITaskReadStore` for re-reads.
- Controllers: switch every `[FromHeader(Name = "If-Match")] string ifMatch` to `string? ifMatch` and call
  `IfMatchHeader.TryParse(...)` first; set the ETag with `IfMatchHeader.Format(version)`; positions through `PositionValue.Parse`.
- Limits are domain constants: `TaskItem.TitleMaxLength` 200, `DescriptionMaxLength` 20000, `CommentBodyMaxLength` 10000.
- The fakes live in `TaskPilot.Domain.Tests.Tasks.Commands.Fakes`; the clock fake is `TaskPilot.Domain.Tests.Identity.Auth.FakeClock`.
