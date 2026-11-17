# Kanban backend contract (task 3.1)

Section 2 of the lead prompt, verbatim (K1-K13), followed by the lead amendments A1-A12. The amendments win where they differ; each
one is also a DECISION line in `status.md`. Layering since ADR 0066: `TaskPilot.Domain.Contracts` (model, ports, read models,
errors), `TaskPilot.Domain.Impl` (application services, `AddDomain`), `TaskPilot.Infrastructure.Impl` (EF, repositories, read
stores), `TaskPilot.Api` (thin controllers, DTOs, Http helpers). Namespaces are unchanged (`TaskPilot.Domain.*`,
`TaskPilot.Infrastructure.*`).

## Section 2: fixed decisions (do not revisit)

K1  Scope. Implemented (stub -> real): CreateTask, UpdateTask, MoveTask, PromoteTask, BlockTask,
    UnblockTask, AssignTask (human assignees only, K7), AddComment, EditComment.
    Stays 501, untouched: AddLink, RemoveLink, attachments (3.4), every agents-module operation,
    AssignTask with an agent assignee (3.7). Not built: task deletion, comment deletion (not in the
    domain nor the contract; Won't for the MVP, record in the final summary). No domain event
    handlers: NoOpDomainEventDispatcher stays (activity timeline is 3.4, choreography 3.6/3.7);
    events keep being raised by the aggregates.
K2  Layering. One application service per area in Domain.Impl (e.g. Tasks/Commands/TaskCommands,
    Tasks/Commands/CommentCommands; names are the architect's call), registered in AddDomain,
    returning Result / Result<T> (ADR 0005 Result pattern), taking the current user (UserId +
    isAdmin) and a TimeProvider for `now`. Controllers stay thin: bind, call the service, map with
    the shared ToActionResult/ToProblem helpers, set ETag/Location. No EF, no business rule in Api.
    Every write returns the same DTO the read endpoint returns (TaskDto with ETag, CommentDto),
    re-read through the existing read store after the save so board, detail and write responses
    never diverge.
K3  Access. Every operation first resolves the task's project and checks it with
    IProjectAccessService using the same visibility rule as the board/detail queries (admin sees
    all; a member needs a team granted on the project). Missing or inaccessible task/project ->
    404 `Tasks.NotFound` / project not-found code (ADR 0033, 404 over 403). Writing in an archived
    project -> the existing ProjectErrors.Archived mapping. Role-based policies beyond this are
    task 3.2: do not add them, but keep the check in one place so 3.2 can extend it.
K4  Concurrency (ADR 0039, becomes Accepted in this task).
    - ETag = `"<Version>"` exactly as GetTask already emits it. Every task write response sets it.
    - If-Match required on UpdateTask, MoveTask, PromoteTask, BlockTask, UnblockTask, AssignTask,
      EditComment. Missing -> 428 `Common.PreconditionRequired`; not matching the current version
      -> 412 `Common.PreconditionFailed`; malformed -> 400. Fix the known gap: a missing required
      If-Match must reach the 428 path, not the default 400 model-binding error.
    - The check must be atomic, not compare-then-save: the expected version is handed to
      persistence and becomes the original value of the `Version` concurrency token, so the UPDATE
      only succeeds if the row is unchanged; DbUpdateConcurrencyException -> 412. Design the port
      for this in Domain.Contracts (architect's call: e.g. an `expectedVersion` on the repository
      Update/Get, or a unit-of-work method); Infrastructure implements it.
    - AddComment and CreateTask take no If-Match (append-only) but still bump the version.
    - CreateTask reserves the number with Project.ReserveTaskNumber in the same unit of work; on a
      concurrency conflict caused by a parallel create, retry the whole create up to 3 times, then
      409 `Common.ConcurrencyConflict` (add the error if it does not exist).
K5  Board ordering (ADR 0052). Position is the fractional index supplied by the client.
    - CreateTask: new task goes to the end of Backlog (max Backlog position + 1, or 1 when empty).
    - UpdateTask with `position`: reorder inside the current column (TaskItem.Move).
    - MoveTask with `position`: the column change command, then Move(position). Without
      `position`: append at the end of the target column.
    - Positions never get renumbered server-side in this task. `double` in the contract maps to
      `decimal` in the domain; reject NaN/Infinity with 400.
K6  Transitions. MoveTask goes through TaskTransitions.ForDrag(from, to) and then the TaskItem
    command it returns; anything else -> 409 `Tasks.InvalidTransition`. Changes to the domain:
    - NEW: Backlog -> ToDo by a human is allowed (supersedes ADR 0015 with a new ADR; Pablo's
      decision: the analyst agent becomes an aid, not a mandatory gate). ForDrag(Backlog, ToDo)
      maps to a new BoardDragCommand `PromoteManually`, backed by a new
      `TaskItem.PromoteManually(Score score, Actor by, DateTimeOffset now)`: valid only from
      Backlog; refused for an agent actor (`Tasks.ManualPromotionRequiresHuman`); refused when
      blocked (`Tasks.Blocked`, ADR 0017); sets Score and moves to ToDo raising TaskStatusChanged
      exactly like PromoteToToDo. MoveTask gains an optional `score` (int); required when the
      move is Backlog -> ToDo (`Tasks.ScoreRequired`, 400), must be a valid Score
      (`Common.ScoreInvalid`), and rejected with 400 on every other move (so clients do not believe
      it was stored).
    - PromoteTask (refinement-based promotion) is implemented as specified: load the
      RefinementRound, check it belongs to the task, ToReadyRefinement(), PromoteToToDo with the
      current human actor. It is reachable only once rounds can reach Ready (task 3.6); unit test
      it with fakes. If a task already left Backlog manually, PromoteTask returns 409
      InvalidTransition (no special case). An open refinement round on a manually promoted task is
      left as is: DECISION recorded, resolved in 3.6.
    - All other guards stay exactly as the domain has them: Done is terminal (ADR 0016), a
      blocked task can move back but not forward (ADR 0017), StartDoing needs an assignee.
    - Update docs/architecture/state-machines/task-status.md (diagram + transition table) and
      rule-coverage.md for the new transition.
K7  Assignment (AssignTask, human only).
    - Assignee kind Human: the user must exist, be active and have access to the project
      (404-style `Tasks.AssigneeNotAccessible` validation error otherwise). No current assignee ->
      TaskItem.Assign. Current assignee is another human -> TaskItem.Reassign with the domain's own
      rules (context note and working branch required: the contract's contextNote/workingBranch
      fields; errors as the domain returns them). Same assignee -> 409 SameAssignee.
    - Assignee kind Agent, or the current assignee is the agent: keep returning the 501
      `Common.NotImplemented` problem with detail "Agent hand-over arrives with task 3.7". Unassign
      is not in the contract: not built.
K8  Editing. NEW domain command `TaskItem.EditDetails(string? title, string? description,
    DateTimeOffset now)`: refused in Done (`Tasks.TaskClosed`), title required and trimmed,
    max lengths as in CreateTaskRequest (title 200; description: pick a limit consistent with the
    DB column, DECISION), raises no event in this task (activity is 3.4; add the event only if the
    domain model doc already plans it). UpdateTask becomes a JSON merge patch (RFC 7396) over
    `title`, `description`, `position`: absent = unchanged, `title: null` = 400, `description:
    null` = empty string. At least one field required (400 otherwise). Contract change: add the two
    fields to UpdateTaskRequest in docs/api/modules/tasks.yaml and the C# DTO, and the `score`
    field to MoveTaskRequest; write ADRs for K6 and K8 changes.
K9  Block. BlockTask -> TaskItem.FlagBlocked(reason, human actor); UnblockTask ->
    TaskItem.ClearBlock. Errors as the domain returns them (AlreadyBlocked, NotBlocked,
    BlockReasonRequired).
K10 Comments. AddComment -> TaskItem.AddComment(human actor, body, replyTo): 201 + Location
    (`tasks/{taskId}/comments/{commentId}`) + CommentDto, oldest-first ordering unchanged in
    ListComments. EditComment (merge patch, If-Match on the TASK version as ADR 0039 says) ->
    TaskItem.EditComment: only the author (403 `Tasks.NotCommentAuthor`), agent comments
    immutable (403), 404 for an unknown comment. Body max length: pick one consistent with the DB
    column (DECISION), same for both operations.
K11 Errors. Every error is problem+json through the shared mapping (ADR 0031) with the domain
    error code. Fix the second known gap while you are here: framework model-binding/validation
    errors must produce the contract's validation problem shape (`code`, `errors`), via
    InvalidModelStateResponseFactory in one place. Every new DomainError has a row in the error
    mapping docs and a unit test, as TaskErrorsTests does today. Remove `501` from the
    ProducesResponseType list of each operation that is now implemented (keep it on AssignTask).
K12 Tests (no new packages; integration tests against SQL Server stay in task 3.8).
    - Domain.Tests: every new/changed domain rule (PromoteManually, EditDetails, ForDrag
      Backlog->ToDo, the new errors), same style as the existing tests.
    - Unit tests for every Domain.Impl command service method, success + each error branch
      (access, not found, concurrency, transition, validation), with hand-written fakes for the
      ports (no mocking library unless one is already referenced).
    - Api.Tests: If-Match parsing (missing -> 428, malformed -> 400, mismatch -> 412), the
      validation problem factory, and the new error mappings.
    - API E2E in the existing Playwright suite (web/e2e/api-kanban.spec.ts, Playwright `request`
      fixture, against the compose stack, using the seeded admin and the seeded members ada and
      grace): create task -> edit title/description (ETag changes) -> reorder -> assign to ada ->
      Backlog->ToDo with score -> ToDo->Doing -> Doing->Review -> Review->Done; Backlog->Doing ->
      409; Done->anything -> 409; Backlog->ToDo without score -> 400; stale If-Match -> 412;
      missing If-Match -> 428; block then move forward -> 409, move back allowed, unblock;
      add comment, reply, edit own comment, grace edits ada's comment -> 403; a member without
      access gets 404; every write is visible in GET board and GET task. Tests create their own
      tasks and never depend on ordering of other tests' data.
K13 Docs and contract parity. docs/api: update tasks.yaml (K6, K8 fields, descriptions of the
    rules, 428/412/409 examples), re-bundle with
    `npx @redocly/cli@latest bundle docs/api/openapi.yaml -o docs/api/dist/openapi.bundled.yaml`,
    lint 0/0, update coverage.md (operation -> implemented in 3.1 / still 501 + task). Re-run the
    runtime-vs-contract parity check used in docs/orchestration/api-controllers/status.md: 64
    operations, no missing or extra, same status codes and parameters.

## Lead amendments (A1-A12)

A1  Error codes follow the published contract (`docs/api/conventions.md` section 2), not the `Common.*` names of K4:
    428 `Concurrency.PreconditionRequired`, 412 `Concurrency.PreconditionFailed`, and the 409 after the CreateTask/AddComment retries
    `Concurrency.Conflict`. Malformed `If-Match` -> 400 `Validation.Failed` with `errors["If-Match"]`. Framework model-binding and
    validation errors -> 400 `Validation.Failed` with `errors` (the existing `ProblemResponses.ValidationCode`). Missing/inaccessible
    task stays `Tasks.NotFound` (as GetTask already answers); missing/inaccessible project on CreateTask is `Projects.NotFound`.
A2  `If-Match` format: exactly one strong entity tag `"<long>"` (the same text `ETag` carries). `W/` weak tags, lists, `*` and
    anything not parsing as a decimal `long` are malformed (400). DECISION owner WS0 may accept `*` only if it documents why.
A3  Order of checks in every task write (one shared guard, WS0 builds it in Domain.Impl so WS1 and WS2 use the same code):
    1. load the task (whole aggregate) -> missing -> 404 `Tasks.NotFound`;
    2. project access through `IProjectAccessService` -> no access -> 404 `Tasks.NotFound` (never 403);
    3. project archived -> 409 `Projects.Archived`;
    4. when the operation takes `If-Match`: expected version != loaded version -> 412 BEFORE any domain rule runs (a stale client
       must reload, not get a misleading 409);
    5. the domain command(s);
    6. save with the expected version (If-Match operations) or the loaded version (append-only operations) as the ORIGINAL value of the
       `Version` concurrency token; a concurrency failure on save -> 412 for If-Match operations; for the append-only operations
       (CreateTask, AddComment) the whole command is retried from step 1 on a fresh unit of work up to 3 attempts, then 409
       `Concurrency.Conflict`;
    7. re-read through `ITaskReadStore` (TaskDto + ETag from the re-read `Version`) / the comment read port (CommentDto).
A4  The concurrency failure crosses the port as a value, not as an EF type: Domain.Contracts gets the error(s) (e.g.
    `ConcurrencyErrors.PreconditionFailed` / `.Conflict` or `CommonErrors.*`, WS0 names them) and a port shape that returns a
    `Result` (or a domain exception type defined in Domain.Contracts) when the token check fails. The Api maps those codes to 412 / 409
    in `ResultExtensions` (the `ErrorType` enum may gain a value or the codes may be special-cased as `Unauthorized` is today: WS0's
    call). The retry of A3.6 needs a way to discard the tracked state between attempts (e.g. `IUnitOfWork.DiscardChanges()`):
    WS0 provides it.
A5  WS0 also provides the ports WS1/WS2 need and cannot add themselves (they do not own Domain.Contracts or Infrastructure):
    - max position of a column: e.g. `ITaskItemRepository.GetMaxPositionAsync(ProjectId, TaskStatus)` (+ EF implementation);
    - project access for ANOTHER user (assignee check, K7): e.g. `IProjectAccessService.CanUserAccessAsync(ProjectId, UserId)`
      (+ implementation reusing the same rule: admin sees all, member needs a team grant);
    - a single comment read for the write responses: e.g. `ITaskReadStore.GetCommentAsync(taskId, commentId, userId, isAdmin)`
      (+ `TaskReadStore` implementation, same projection as `ListCommentsAsync`);
    - the shared write guard of A3 and the current-user input record (UserId + IsAdmin) in `Domain.Impl/Tasks/Commands/`;
    - hand-written fakes for every port the command services use, in `TaskPilot.Domain.Tests/Tasks/Commands/Fakes/`, so WS1 and WS2
      write their tests in parallel against the same fakes.
A6  `Tasks.AssigneeNotAccessible` is a Validation error (400, `errors["assignee"]`), the same answer for an unknown, inactive or
    project-less user, so the endpoint does not reveal which users exist ("404-style" = indistinguishable).
A7  MoveTask with `to` equal to the current status -> `ForDrag` answers `Tasks.InvalidTransition` (409). Reordering inside a column is
    UpdateTask `position` only (task-status.md DECISION 4 unchanged).
A8  The actor of every command is `Actor.Human(currentUser.UserId)`; admins act as humans like members. The Api reads the current user
    from the existing `ICurrentUser` (`UserId`, `Role == Role.Admin`).
A9  `TimeProvider` is already registered (`TimeProvider.System` in Infrastructure); services take it by constructor.
A10 A `double` position that is NaN, +/-Infinity, or outside the `decimal` range -> 400 `Validation.Failed` with `errors["position"]`.
A11 The lead adds a seeded member WITHOUT a team (`outsider@taskpilot.example`, display name "Olive Outsider", password
    `Seed__DemoPassword`) before WS3 so the K12 "member without access gets 404" case has a fixture.
A12 ADR ranges unchanged: 0069-0071 WS0, 0072-0073 WS1, 0074 WS2, 0075 WS3 (0068 is the last taken). Only the lead edits
    `docs/adr/README.md`.
