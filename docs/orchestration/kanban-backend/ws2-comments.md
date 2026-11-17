# WS2 - Comments (agent: Claude Code)

Task 3.1 of TaskPilot (Kanban backend). Implement AddComment and EditComment end to end through a Domain.Impl command service and thin
controller actions. WS1 implements the task commands in parallel; WS0 (already merged into your base) built the concurrency port, the
shared write guard, the single comment read port, the fakes and the Api If-Match helper. Read
`docs/orchestration/kanban-backend/ws0-report.md` for their exact API and USE them; do not re-implement them.

Work in the worktree Orca gave you (branched from the integrated `feat/kanban-backend`); check `git branch --show-current` and name it
in the report.

## You OWN (exclusive)

- Your comment command service in `src/TaskPilot.Domain.Impl/Tasks/Commands/` (e.g. `CommentCommands.cs` + input records); one line
  registering it in `DomainServiceCollectionExtensions.AddDomain` (and its assertion in `DomainServiceCollectionExtensionsTests` if
  that test enumerates registrations; WS1 adds its own line, the lead resolves the merge).
- `src/TaskPilot.Api/Controllers/Tasks/CommentsController.cs` (AddComment, EditComment; ListComments unchanged) and comment mapping
  helpers in `src/TaskPilot.Api/Contracts/Tasks/` if needed (not the request DTOs, WS0 owns them).
- Tests: `src/TaskPilot.Domain.Tests/Tasks/Commands/Comment*Tests.cs` (not `Fakes/`).
- ADR 0074 if a decision deserves one (optional). `docs/orchestration/kanban-backend/ws2-report.md`.

NOT yours: WS0 files, `TasksController` and WS1's service, `web/`.

## Work (contract K2, K3, K4, K10, K11, A1-A9)

1. AddComment (`POST tasks/{taskId}/comments`, no If-Match): guard (A3: 404 / archived 409); `TaskItem.AddComment(human, body,
   replyTo, now)` (`replyTo` unknown -> the domain's `Tasks.CommentNotFound`: DECISION on status, the domain says NotFound -> 404;
   consider whether a 400 with `errors["replyTo"]` is clearer and record it); body max length: DECISION consistent with the DB
   column (`Body` is `nvarchar(max)`) and the same as EditComment (enforce via the request DTO attribute WS0 added, or ask in Requests
   if WS0 did not add one, and enforce it in the service meanwhile); save with the loaded version as original token, on a concurrency
   failure discard and retry up to 3 attempts, then 409 `Concurrency.Conflict` (A3.6); 201 + `Location`
   (`/api/v1/tasks/{taskId}/comments/{commentId}`) + CommentDto re-read through the single comment read port. The task version bumps.
2. EditComment (merge patch, If-Match on the TASK version, ADR 0039): guard with the expected version (412 before rules);
   `TaskItem.EditComment(commentId, human, body, now)`: unknown comment -> 404 `Tasks.CommentNotFound`, not the author -> 403
   `Tasks.NotCommentAuthor`, agent comment -> 403 `Tasks.AgentCommentImmutable`, empty body -> 400; save atomically (412 on conflict);
   200 + CommentDto. DECISION: whether to set the task `ETag` header on the comment responses (useful for the next If-Match: the
   comment edit bumps the task version); record it.
3. Controller thin; remove `501` from `ProducesResponseType` of AddComment and EditComment; keep routes, names, parameters and the other
   status codes as in the contract. ListComments output unchanged (oldest first).

## Acceptance

The three backend commands pass. Unit tests for every service method: success, reply success, reply to unknown, not found, no access,
archived, empty body, too long, retry then success, 3 conflicts -> 409, edit success, 412 pre-check, 412 on save, not author 403,
agent comment 403, unknown comment 404 - against WS0's fakes (if a knob is missing, write a local fake in your test file and say so).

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
