# TD-A report: task detail read API

Status: done. `dotnet build TaskPilot.slnx -c Release` 0 warnings 0 errors, `dotnet format --verify-no-changes` clean, `dotnet test` green (Domain.Tests 897, Api.Tests 37). The Api was not started and `TaskReadStore` was not run against SQL Server (see "Not verified").

## Built

- `Domain.Contracts/Tasks/Queries`: `ITaskReadStore`, `TaskDetailReadModel`, `TaskLinkReadModel`, `ReassignmentReadModel`, `CommentReadModel`, `ActivityEntryReadModel`, `ReadPage<T>`; `TaskErrors.NotFound` and `TaskErrors.CursorInvalid`.
- `Domain.Impl/Tasks/Queries/TaskQueries` registered in `AddDomain`.
- `Infrastructure.Impl/Queries/TaskReadStore` registered in `AddReadQueries`.
- Api: `GetTask` (with `ETag`), `ListComments`, `ListTaskActivity` replace the 501 stubs; `TaskDetailMappings`; DTOs gained `projectName`, `projectKey`, `reporterDisplayName`, `assigneeDisplayName` (TaskDto), `authorDisplayName` (CommentDto), `actorDisplayName` (ActivityEntryDto), appended as the last positional parameters.
- `docs/api/modules/tasks.yaml` schemas and examples updated, `docs/api/dist/openapi.bundled.yaml` re-bundled. ADR 0067 (Proposed) plus README row.
- `TaskQueriesTests`: visibility matrix (admin, member, outsider) for all three queries, missing task, comment order (oldest first), activity order (newest first), paging and cursor, malformed cursors, agent display name.

## DECISION lines

- DECISION: cursors are opaque base64 offsets (`o:<n>`), store fetches `limit + 1`; malformed cursor gives 400 `Tasks.CursorInvalid`.
- DECISION: missing and inaccessible tasks both return `Tasks.NotFound` (404, ADR 0033); comment and activity lists check visibility first so an inaccessible task yields 404, not an empty page.
- DECISION: `GetTask` returns `ETag: "<version>"` using the board's rowversion-to-int64 conversion.
- DECISION: actors whose user row is missing are shown as "Unknown user"; the agent is always "AI Agent".
- DECISION: reassignments ordered oldest first by `At`, as the contract says.
- DECISION: no Api.Tests added; the Api layer only maps results and the existing `ResultMappingTests` cover `ToActionResult`.
- DECISION: kept the board's in-memory user-name filter instead of a typed `Contains`, because it is proven to translate.

## Not verified

- `TaskReadStore` queries (shadow FK `EF.Property` filters on `Comment`, `Reassignment`, `TaskLink`; complex-type projections) compile but were never executed: the repo has no database-backed test and I did not start processes. First real run should be the e2e smoke against the compose stack; watch `GetTask` first.

## For TD-B (web)

JSON is camelCase, enums as strings; new field names are exactly those above. Comment and activity pages are `{ items, nextCursor }`. `assigneeDisplayName` is null only when unassigned.
