# WS1 (Task commands) report - task 3.1 Kanban backend

Branch: `Pablovide/feat-kanban-backend-ws1` (from `2e56d2c`). Nothing pushed.

## Summary

CreateTask, UpdateTask, MoveTask, PromoteTask, BlockTask, UnblockTask and AssignTask (human only) are implemented in one Domain.Impl
service (`TaskCommands`) on top of WS0's guard, concurrency port and fakes, with thin controller actions. Build 0 warnings, format
clean, all tests green (Domain.Tests 1036 = 946 + 90 new; Api.Tests 84 unchanged). Not verified: controller-level behaviour (no
Api.Tests added for it, Api not started) and everything against real SQL Server (task 3.8).

## Files

- `src/TaskPilot.Domain.Impl/Tasks/Commands/`: `TaskCommands.cs`, `UpdateTaskInput.cs`, `MoveTaskInput.cs`, `AssignTaskInput.cs`,
  `TaskCommandErrors.cs` (one public type per file, enforced by a convention test).
- `src/TaskPilot.Domain.Impl/DomainServiceCollectionExtensions.cs` (+1 line, `TaskCommands` scoped) and its test assertion.
- `src/TaskPilot.Api/Controllers/Tasks/TasksController.cs` (seven actions), `src/TaskPilot.Api/Contracts/Tasks/TaskErrorFields.cs`
  (error code -> `errors[field]` name).
- `src/TaskPilot.Domain.Tests/Tasks/Commands/TaskCommandsTests.cs` (+ two local fakes, see Tests).

## Decisions implemented

K1-K3, K4/A3 (every If-Match op: guard Load -> domain -> guard Save with the header version -> re-read), K5 (append positions), K6
(ForDrag, score rules, PromoteTask), K7 + A6 (assign / reassign / same / not accessible / 501), K8 (merge patch), K9, K11, A1, A7
(same column -> 409), A8, A10 (controller via `PositionValue.Parse`). 501 removed from the six implemented operations, kept on AssignTask.

## Tests added (90, Domain.Tests)

`TaskCommandsTests`: shared guard branches run through all six If-Match operations (not found, no access, archived, stale 412,
6 x 4 = 24 cases) + 412 on save (4); CreateTask (append position, empty backlog, project missing / no access / archived, title
required, too long, retry then success, 3 failures -> Conflict, re-read hidden); UpdateTask (both fields, absent field kept, null
description, null title, too long, empty patch, position, both in one save, Done); MoveTask (score required / invalid / not allowed,
promote, explicit and appended positions, invalid transitions, same column, Done terminal, StartDoing without assignee, Review ->
Done, blocked forward refused / back allowed); PromoteTask (success, unknown round, other task's round, open round, task already out
of Backlog); Block / Unblock (success and each error); AssignTask (first assign, not accessible, access granted, same assignee,
reassign, note / branch required, invalid branch, Done, agent assignee 501, agent current assignee 501).
Local fakes in the test file (WS0's untouched): `RepositoryBackedReadStore` (builds the read model from the repo + unit-of-work
version, needed because a created task's id is unknown up front) and `AssigneeAccessGate` (WS0's `AllowAll = false` also hides the
project from the current user, so it cannot express "assignee without access").

## Verification (from `src/`)

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 1036 passed, Api.Tests 84 passed, 0 failed |
| Controller actions / runtime-vs-contract parity | NOT RUN (Api not started; routes, names, parameters, status codes untouched except nullable If-Match) |
| SQL Server behaviour, E2E | NOT RUN (task 3.8 / WS3) |

## DECISION items

1. `now` is a parameter of every service method; the controller reads `TimeProvider`. Why: the existing convention test
   `DomainNeverReadsTheSystemClock` forbids any clock read in the Domain assemblies, which overrides the "TimeProvider by
   constructor" wording of K2/A9. Rejected: editing the convention test (not mine).
2. The 501 for agent hand-over is produced by the service (`TaskCommandErrors.AgentHandOverNotImplemented`, recognised by reference
   in the controller and answered as 501 problem+json with detail "Agent hand-over arrives with task 3.7"), for an agent assignee and
   for an agent current assignee, after the guard (404/409/412 keep precedence). Rejected: controller deciding from the request kind
   (would bypass the guard order); a new `ErrorType` (WS0 owns `ResultExtensions`).
3. MoveTask applies the position BEFORE the column command: `Move` refuses Done tasks, so after Review -> Done it would always fail;
   nothing is saved when the command then fails, so the order is not observable.
4. UpdateTask: `EditDetails` then `Move`, one save, all or nothing; empty patch = `Validation.Failed` (`TaskCommandErrors.EmptyPatch`,
   also checked in the controller path via the service); absent title/description keep their current value.
5. PromoteTask: an unknown round and a round of another task both answer `Tasks.RoundMismatch` (400), so rounds of invisible tasks are
   not revealed; a non-Ready round -> `Refinement.NotReady`.
6. First assignment ignores `workingBranch` / `contextNote` (`TaskItem.Assign` has nowhere to store them). Reassign passes no instruction.
7. CreateTask checks title/description max lengths in the service (the domain `Create` does not), after reserving the number.
8. Assignee access: no separate user lookup; `CanUserAccessAsync` already answers false for unknown / inactive users (A6).
9. Controller maps validation errors to `errors[field]` via `TaskErrorFields` (title, description, score, assignee, workingBranch,
   contextNote, reason, refinementRoundId); `Location` of CreateTask is `/api/v1/tasks/{id}`.
10. No ADR written (decisions above are implementation-level).

## Requests for changes outside owned files

- `docs/api/coverage.md`: mark the seven operations implemented in 3.1 (AssignTask: human only, agent still 501).
- Lead: confirm decision 1 (or relax the clock convention test) and the DI line merge with WS2's registration.
- Lead: run the runtime-vs-contract parity check (the `[FromHeader] string? ifMatch` change is intended by WS0's helper).
