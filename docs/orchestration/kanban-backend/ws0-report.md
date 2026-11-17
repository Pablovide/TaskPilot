# WS0 (Foundation) report - task 3.1 Kanban backend

Branch: `Pablovide/feat-kanban-backend-ws0` (from `bb2ddc9`). Nothing pushed.

## Summary

Domain changes (PromoteManually, EditDetails, ForDrag Backlog->ToDo, new errors), the atomic optimistic concurrency port with its EF
implementation, the shared write guard, the extra ports, the shared test fakes, the Api If-Match helper / 412-428 mapping / validation
problem factory / merge-patch DTOs, the contract + state machine docs and ADRs 0069-0071 are done. Build 0 warnings, format clean,
all tests green (Domain.Tests 946 = 897 + 49 new; Api.Tests 84 = 37 + 47 new), redocly lint 0 errors / 0 warnings, bundle regenerated.
Not verified: the running host's runtime OpenAPI schema (the brief forbids starting the Api) and the conditional UPDATE against real SQL
Server (task 3.8).

## Files

- Domain.Contracts: `Common/ConcurrencyErrors.cs` (new), `Common/Results/ErrorType.cs` (+2 values), `Common/Primitives/IOptimisticUnitOfWork.cs` (new),
  `Tasks/TaskErrors.cs`, `Tasks/TaskItems/{TaskItem,TaskTransitions,BoardDragCommand,ITaskItemRepository}.cs`,
  `Tasks/Queries/ITaskReadStore.cs`, `Identity/Auth/IProjectAccessService.cs`.
- Domain.Impl: `Tasks/Commands/{CommandUser,GuardedTask,TaskWriteGuard}.cs`, `DomainServiceCollectionExtensions.cs` (guard registered scoped).
- Infrastructure.Impl: `Persistence/EfUnitOfWork.cs`, `Persistence/Repositories/Tasks/TaskItemRepository.cs`, `Queries/TaskReadStore.cs`,
  `Identity/ProjectAccessService.cs`, `InfrastructureServiceCollectionExtensions.cs` (registration line, see Requests).
- Api: `Http/{IfMatchHeader,ValidationProblemFactory,PositionValue}.cs` (new), `Http/ResultExtensions.cs`, `Program.cs` (factory registration),
  `Contracts/Tasks/{UpdateTaskRequest,MoveTaskRequest,EditCommentRequest,CreateTaskRequest,AddCommentRequest}.cs`.
- Tests: `Domain.Tests/Tasks/TaskItems/{TaskItemManualPromotionTests,TaskItemEditDetailsTests,TaskTransitionsTests}.cs`,
  `Domain.Tests/Tasks/TaskErrorsTests.cs`, `Domain.Tests/Common/ConcurrencyErrorsTests.cs`, `Domain.Tests/Tasks/Commands/TaskWriteGuardTests.cs`,
  `Domain.Tests/Tasks/Commands/Fakes/{FakeRepositories,FakeServices}.cs`, `Api.Tests/Http/ConcurrencyHttpTests.cs`,
  `Api.Tests/Infrastructure/ProjectAccessServiceTests.cs`.
- Docs: `docs/api/modules/tasks.yaml`, `docs/api/modules/projects.yaml` (stale examples fixed), `docs/api/conventions.md`,
  `docs/api/dist/openapi.bundled.yaml`, `docs/architecture/state-machines/task-status.md`, `docs/domain/{rule-coverage,domain-model}.md`,
  ADRs 0069, 0070, 0071 (all Accepted), a "Note: superseded" line in ADR 0015.

## Decisions implemented

K4/A1/A3/A4 (concurrency, check order, value-typed failure, discard), K5 (max position port), K6 (PromoteManually, ForDrag, score rules in
docs), K8 (EditDetails, merge patch), K11/A1 (validation factory, 428/412/409 mapping), A2 (strict If-Match), A5 (ports, guard,
CommandUser, fakes), A6 (`Tasks.AssigneeNotAccessible` Validation), A8 (`CommandUser.Actor` is always human), A10 (position validation),
A12 (ADR range).

## Exact API for the WS1/WS2 briefs

### Namespaces
`TaskPilot.Domain.Tasks.Commands` (guard), `TaskPilot.Domain.Common` (`ConcurrencyErrors`), `TaskPilot.Domain.Common.Primitives`
(`IOptimisticUnitOfWork`), `TaskPilot.Api.Http` (helpers).

### Current user
```csharp
public sealed record CommandUser(UserId UserId, bool IsAdmin) { public Actor Actor => Actor.Human(UserId); }
```

### Port: `IOptimisticUnitOfWork : IUnitOfWork` (inject this, not `IUnitOfWork`; `IUnitOfWork` still resolves to the same instance)
```csharp
long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate);
Task<Result> SaveChangesAsync<TId>(AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken ct = default);
Task<Result> SaveCheckedAsync(CancellationToken ct = default);   // every tracked aggregate vs its loaded version
void DiscardChanges();
```
Failure value: `ConcurrencyErrors.PreconditionFailed` (ErrorType.PreconditionFailed -> 412).
`ConcurrencyErrors.{PreconditionRequired (428), PreconditionFailed (412), Conflict (409, kind Conflict)}`.

### Guard: `TaskWriteGuard` (scoped, registered in `AddDomain`)
```csharp
Task<Result<GuardedTask>> LoadAsync(TaskItemId taskId, long? expectedVersion, CancellationToken ct = default);
Task<Result> SaveAsync(GuardedTask guarded, long? expectedVersion, CancellationToken ct = default);
Task<Result<T>> RunAppendOnlyAsync<T>(Func<CancellationToken, Task<Result<T>>> attempt, CancellationToken ct = default);
const int MaxAppendOnlyAttempts = 3;
sealed record GuardedTask(TaskItem Task, Project Project, long LoadedVersion);
```
- `LoadAsync` = A3 steps 1-4: missing task / no access / missing project row -> `TaskErrors.NotFound`; archived ->
  `ProjectErrors.Archived`; `expectedVersion` set and different from the loaded version -> `ConcurrencyErrors.PreconditionFailed`. Pass
  `null` for append-only operations (AddComment). The project is returned (tracked) so CreateTask-style code can use it.
- `SaveAsync(guarded, expected)`: If-Match ops pass the header version; append-only pass `null` (loaded version is used). A stale
  write returns `PreconditionFailed` (412 for If-Match ops).
- `RunAppendOnlyAsync`: wrap the WHOLE attempt (load, domain, save). A `PreconditionFailed` result triggers `DiscardChanges()` and a new
  attempt; after 3 attempts -> `ConcurrencyErrors.Conflict`. Any other result is returned as is.
- CreateTask does not use `LoadAsync` (no task yet): inside `RunAppendOnlyAsync` load the project with `IProjectRepository`, check
  `IProjectAccessService.CanAccessAsync` (-> `ProjectErrors.NotFound`, A1), `project.ReserveTaskNumber()`, `tasks.AddAsync`,
  `IOptimisticUnitOfWork.SaveCheckedAsync()` (the Project row's `Version` is checked there too).
- Every command MUST set `UpdatedAt` (all TaskItem commands do) so EF issues the conditional UPDATE.
- Typical If-Match service method:
```csharp
var g = await guard.LoadAsync(id, expectedVersion, ct);        if (g.IsFailure) return Result.Failure(g.Error);
var r = g.Value.Task.Move(position, now);                      if (r.IsFailure) return r;
var s = await guard.SaveAsync(g.Value, expectedVersion, ct);   // 412 on a race
return s.IsFailure ? s : /* re-read via ITaskReadStore.GetAsync */ ...;
```

### Other ports
- `ITaskItemRepository.GetMaxPositionAsync(ProjectId, TaskStatus, ct) : Task<decimal?>` (null = empty column; CreateTask: `(max ?? 0) + 1`).
- `IProjectAccessService.CanUserAccessAsync(ProjectId, UserId, ct)`: same rule for another user; unknown or inactive user = false.
- `ITaskReadStore.GetCommentAsync(taskId, commentId, userId, isAdmin, ct) : Task<CommentReadModel?>`.
- Domain: `TaskItem.PromoteManually(Score, Actor, now)`, `TaskItem.EditDetails(string? title, string? description, now)`,
  `TaskItem.TitleMaxLength = 200`, `DescriptionMaxLength = 20000`, `CommentBodyMaxLength = 10000`, `BoardDragCommand.PromoteManually`.
- New errors (`TaskErrors`): `TitleTooLong`, `DescriptionTooLong`, `ManualPromotionRequiresHuman` (Forbidden), `ScoreRequired`,
  `ScoreNotAllowed`, `AssigneeNotAccessible` (all Validation). The service applies `ScoreRequired` / `ScoreNotAllowed` /
  `ScoreInvalid` (via `Score.Create`) around `ForDrag`.

### Api helpers (`TaskPilot.Api.Http`)
```csharp
// Controller parameter: nullable string, so MVC does not answer its own 400; OpenAPI still shows it required.
[FromHeader(Name = IfMatchHeader.Name)] string? ifMatch
if (!IfMatchHeader.TryParse(ifMatch, HttpContext, out var expectedVersion, out var problem)) return problem;
//   missing -> 428 Concurrency.PreconditionRequired ; malformed -> 400 Validation.Failed errors["If-Match"]
Response.Headers.ETag = IfMatchHeader.Format(version);     // "\"<version>\""
var pos = PositionValue.Parse(request.Position);           // Result<decimal?>; failure -> pos.Error.ToProblem(HttpContext, PositionValue.Field)
result.ToActionResult(HttpContext, ...)                    // ResultExtensions maps 412 / 428 / 409 by ErrorType/code
```
`UpdateTaskRequest` exposes `Title`, `Description`, `Position` plus `HasTitle`, `HasDescription`, `HasPosition`, `HasAnyField`
(`[JsonIgnore]`). The controller must answer 400 for `!HasAnyField` and for `HasTitle && Title is null` (use
`TaskErrors.TitleRequired.ToProblem(HttpContext, "title")`), and map `description: null` to `EditDetails(..., null)`. When only
`description` is patched, pass the current title to `EditDetails` (it requires a title). `MoveTaskRequest.Score` is `int?`.

### Fakes (`TaskPilot.Domain.Tests.Tasks.Commands.Fakes`, do not edit; knobs documented in XML comments)
- `FakeTaskItemRepository` (`Items`, `Added`, `Updated`), `FakeProjectRepository` (`Items`, `Added`, `Updated`), `FakeUserRepository`
  (`Items`), `FakeRefinementRoundRepository` (`Items`).
- `FakeProjectAccessService`: `AllowAll` (default true), `DeniedProjects`, `UserAccess` (`(ProjectId, UserId)` pairs when `AllowAll` is false).
- `FakeTaskReadStore`: `Tasks` (by Guid), `Comments`, `IsVisible` (Func taskId,userId,isAdmin), `Calls` log.
- `FakeOptimisticUnitOfWork`: `FailNextSaves` (next N Result saves fail with PreconditionFailed), `SetVersion(aggregate, v)` (default
  version 1), `BeforeSave` hook (simulate a race), counters `SuccessfulSaves`, `SaveAttempts`, `Discards`, `LastExpectedVersion`.
- Clock: reuse `TaskPilot.Domain.Tests.Identity.Auth.FakeClock(DateTimeOffset)` (`Now` settable). Existing test data helpers:
  `TaskPilot.Domain.Tests.Tasks.TaskItems.TaskTestData`.
- Guard construction in tests: `new TaskWriteGuard(tasks, projects, access, uow)`.

## Tests added (96)

Domain.Tests (+49): `TaskItemManualPromotionTests` (6: success+event, 4 non-Backlog statuses, agent, blocked, guard order, null actor),
`TaskItemEditDetailsTests` (11 cases incl. Done, empty/whitespace/null title, too long, limit passes, null description, trimming),
`TaskTransitionsTests` (full 25-pair matrix now includes PromoteManually, + Backlog-only-to-ToDo), `TaskErrorsTests` (6 new codes/kinds),
`ConcurrencyErrorsTests` (4), `TaskWriteGuardTests` (16: every guard branch and order, save versions, race, retry 1/3/give up/no retry
on other errors, composition with the fake).
Api.Tests (+47): `ConcurrencyHttpTests` (If-Match missing/blank, valid, weak, list, `*`, unquoted, signed, overflow, TryParse 428 / 400
shapes, 412/428/409 mapping, validation factory shape, field names, merge-patch absent vs null, flags not on the wire, score on move,
position NaN/Infinity/out of range), `ProjectAccessServiceTests` (+2 for `CanUserAccessAsync`).

## Verification (from `src/`)

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 946 passed, Api.Tests 84 passed, 0 failed |
| `npx @redocly/cli@latest lint docs/api/openapi.yaml` | valid, 0 errors, 0 warnings |
| `npx @redocly/cli@latest bundle docs/api/openapi.yaml -o docs/api/dist/openapi.bundled.yaml` | regenerated, committed |
| Runtime OpenAPI schema of `UpdateTaskRequest` (plain nullable props) | NOT RUN (Api must not be started); designed so: presence flags are `[JsonIgnore]`, no converter |
| Conditional UPDATE against SQL Server | NOT RUN (integration tests are task 3.8) |

## DECISION items

1. Concurrency port is a new interface `IOptimisticUnitOfWork : IUnitOfWork` instead of changing `IUnitOfWork` (existing callers and fakes
   untouched). `EfUnitOfWork` is registered once and exposed as both interfaces. Rejected: adding members to `IUnitOfWork`.
2. New `ErrorType.PreconditionFailed` / `PreconditionRequired` (rather than special-casing codes like `Unauthorized`): the domain port
   reports them as values. `Concurrency.Conflict` is a plain Conflict-kind error.
3. The port returns `PreconditionFailed` for both flavours; append-only commands turn it into `Conflict` only after 3 attempts
   (`TaskWriteGuard.RunAppendOnlyAsync`), If-Match commands pass it through as 412.
4. `If-Match: *` is rejected (A2 default): it would defeat the conditional UPDATE.
5. Description max 20000 characters, comment body max 10000, title 200 (limits are domain constants; comment limit applied in the DTOs
   only, `TaskItem.AddComment` does not enforce it).
6. `EditDetails` validates both fields before applying either; no event.
7. `Tasks.ManualPromotionRequiresHuman` is kind Forbidden (403); unreachable through the API (actor always human).
8. `Tasks.ScoreNotAllowed` is the name of the "score not allowed on this move" error (Validation).
9. Presence tracking for the merge patch via `init` accessors + `[JsonIgnore]` flags (no converter: it would blank the OpenAPI schema).
   `position: null` is treated as absent.
10. The guard does not take `CommandUser`: `IProjectAccessService.CanAccessAsync` already reads the current user. Task 3.2 will pass it in.
11. `CanUserAccessAsync` reads the user's role and active flag from `IUserRepository`; unknown or inactive = no access.
12. Convention test `ModulesDependOnlyOnThemselvesAndCommon` exempts the `TaskPilot.Domain.Tasks.Commands` namespace (the guard and the
    command services must span Tasks, Projects and Identity). Documented in ADR 0070.
13. Fixed 29 pre-existing redocly warnings (stale examples in `projects.yaml` and the `Board` example in `tasks.yaml`) so the 0/0 lint
    bar holds; no schema changed for that.
14. ADRs: 0069 supersedes 0015 (note added to 0015's body, status line untouched); 0070 implements 0039 (does not change its status);
    0071 covers EditDetails, merge patch, validation factory.

## Requests for changes outside owned files

- `docs/adr/README.md`: add 0069, 0070, 0071 (Accepted); mark 0015 Superseded by 0069; mark 0039 Accepted (implemented by 0070).
- `docs/api/coverage.md`: implementation status rows after WS1/WS2 (not touched, as instructed).
- Edited outside my owned list, minimal and needed to compile/pass: `Infrastructure.Impl/InfrastructureServiceCollectionExtensions.cs`
  (register `EfUnitOfWork` as `IUnitOfWork` and `IOptimisticUnitOfWork`), `Domain.Tests/Identity/Auth/AuthFakes.cs` (`InMemoryTaskRepository`
  got `GetMaxPositionAsync`), `Domain.Tests/Tasks/Queries/TaskQueriesTests.cs` (`GetCommentAsync` on its fake),
  `Domain.Tests/Common/Conventions/DependencyConventionTests.cs` (decision 12). Lead: review those four.
- WS1/WS2 controllers still bind `[FromHeader(Name = "If-Match")] string ifMatch` (non-nullable) today; they must switch to
  `string? ifMatch` + `IfMatchHeader.TryParse` (WS1/WS2 own the controllers).
- No migration was needed (the `Version` rowversion already exists).
