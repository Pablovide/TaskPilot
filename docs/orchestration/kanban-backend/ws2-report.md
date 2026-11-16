# WS2 (Comments) report - task 3.1 Kanban backend

Branch: `Pablovide/feat-kanban-backend-ws2` (from `2e56d2c`). Nothing pushed.

## Summary

AddComment and EditComment work end to end: `CommentCommands` in Domain.Impl uses WS0's guard, optimistic unit of work and comment read
port; `CommentsController` is thin and no longer answers 501. Build 0 warnings, format clean, Domain.Tests 970 (+24), Api.Tests 84, 0 failed.
Not run: SQL Server conditional UPDATE and the live API (task 3.8 / not allowed).

## Files

- `src/TaskPilot.Domain.Impl/Tasks/Commands/{CommentCommands,AddCommentInput,EditCommentInput}.cs`, one line in `DomainServiceCollectionExtensions.cs`.
- `src/TaskPilot.Api/Controllers/Tasks/CommentsController.cs`.
- `src/TaskPilot.Domain.Tests/Tasks/Commands/CommentCommandsTests.cs`, one assertion in `DomainServiceCollectionExtensionsTests.cs`.

## Decisions implemented

K2, K3, K4, K10, K11, A1, A3, A4, A8. AddComment: `RunAppendOnlyAsync` (3 attempts, then 409 `Concurrency.Conflict`), 201 + Location
`/api/v1/tasks/{taskId}/comments/{commentId}` + CommentDto. EditComment: If-Match via `IfMatchHeader`, 412 before rules, 412 on save race.

## Tests added (24)

`CommentCommandsTests` (24 cases): add success, reply, reply to unknown, unknown task, no access, archived, empty body (3), too long + limit,
retry then success, 3 conflicts -> 409; edit success, 412 pre-check, 412 on save, not author, agent comment, unknown comment, unknown task,
no access, archived, empty body (2), too long. The registration assertion is added to an existing test.

## Verification (from `src/`)

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 970 passed, Api.Tests 84 passed |

## DECISION items

1. `now` is a method parameter, not an injected `TimeProvider` (K2 said TimeProvider): the existing convention test
   `DomainNeverReadsTheSystemClock` fails on any `TimeProvider.GetUtcNow` in the Domain assemblies; AuthService already takes `now`. The
   controller reads `TimeProvider`. Rejected: editing the convention test (not owned). WS1 will hit the same.
2. Body max length 10000 (`TaskItem.CommentBodyMaxLength`, same for add and edit), enforced by the DTO attribute and again in the
   service on the trimmed body (`Tasks.CommentBodyTooLong`, Validation, 400 `errors["body"]`). Chosen over relying on the DTO alone so any caller is safe.
3. Unknown `replyTo` keeps the domain's 404 `Tasks.CommentNotFound`; rejected: 400 `errors["replyTo"]` (needs a second code for one rule).
4. No `ETag` header on comment responses: `CommentReadModel` has no task version and a second query is not worth it; clients re-read the task.
5. EditComment checks the body length after the guard (so 412 wins), before the domain rules.
6. Validation errors from the service map to field `"body"` in both actions.

## Requests for changes outside owned files

- `docs/api/coverage.md`: mark AddComment/EditComment implemented in 3.1.
- Optional: add `Tasks.CommentBodyTooLong` to the error mapping docs / a `TaskErrors` home (it lives in `CommentCommands.BodyTooLong` because I do not own `TaskErrors`).
- Lead: WS1's service will need the same `now`-parameter approach (decision 1).
