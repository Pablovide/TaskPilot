# ADR 0067 - Task detail read model and cursor paging

- Status: Proposed
- Date: 2026-10-28

## Context

The task detail page needs `GetTask`, `ListComments` and `ListTaskActivity`. The aggregate holds the data, but the page also needs resolved display names, the project name and key, and a visibility rule identical to the board (ADR 0053, 404 for inaccessible resources per ADR 0033). Loading aggregates through repositories would be one query per navigation and cannot resolve names.

## Decision

- A read port `ITaskReadStore` in `Domain.Contracts` returns flat read models (`TaskDetailReadModel`, `CommentReadModel`, `ActivityEntryReadModel`); `TaskQueries` in `Domain.Impl` turns "null" into `TaskErrors.NotFound` and builds pages. `Infrastructure.Impl/Queries/TaskReadStore` implements it with `AsNoTracking` projections and the shared `ProjectVisibility.VisibleTo` rule.
- A missing task and a task in an invisible project are the same result (`Tasks.NotFound`, 404).
- Display names are resolved in a second query over `User`, as `BoardReadStore` does (EF cannot translate the nested value-object join). The agent is "AI Agent"; an actor whose user no longer exists is "Unknown user".
- Cursors are opaque base64 offsets (`o:<n>`). The store is asked for `limit + 1` rows; an extra row means there is a next page. Comments are ordered oldest first by `(CreatedAt, Id)`, activity newest first by `(OccurredAt desc, Id desc)`; the `Id` tiebreak keeps pages stable. A malformed cursor is `Tasks.CursorInvalid` (400).
- `GetTask` sets `ETag: "<version>"`, the same numeric version the board exposes.
- DTOs gain `projectName`, `projectKey`, `reporterDisplayName`, `assigneeDisplayName` (task), `authorDisplayName` (comment), `actorDisplayName` (activity), all required in C#.

## Options considered

- Keyset cursors on timestamp and id: stable under concurrent inserts, but more code and a larger cursor; offsets are enough for a read-only page and can be swapped behind the opaque cursor later.
- Joining users in SQL: rejected, EF cannot translate the join through the value-object id.
- Loading `TaskItem` and mapping in the API: rejected, it pulls every child collection and cannot resolve names.

## Consequences

- Inserts between page fetches can shift an offset cursor by one row (a duplicate or a skip). Acceptable for this page; revisit with keyset cursors if the write side ships.
- The user-name lookup reads the user table filtered in memory, like the board; fine at current size, to be replaced with a typed `Contains` once verified against SQL Server.
- The read store has no automated test against a real database (none exists in the repo); the `TaskQueries` logic is unit tested with a fake store.
