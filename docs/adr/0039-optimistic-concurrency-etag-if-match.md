# ADR 0039 - Optimistic concurrency with ETag and If-Match

- Status: Accepted (task 3.1; implemented by [ADR 0070](0070-atomic-optimistic-concurrency-port.md))
- Date: 2026-10-22

## Context

Several people (and the agent) edit the same card. Last-write-wins would silently undo a move or reassignment. Every aggregate root already has a `Version` rowversion concurrency token (docs/db/schema.md), a shadow property.

## Decision

Task responses carry `ETag` (the encoded `Version`). Operations that change the task's own fields (`UpdateTask`, `MoveTask`, `PromoteTask`, `BlockTask`, `UnblockTask`, `AssignTask`) require `If-Match`: 428 when missing, 412 on mismatch. `EditComment` and `RemoveLink` also require it, because they are destructive edits of existing child data where a lost update is plausible. The operations that do NOT require `If-Match` are the append-only ones: `AddComment`, `AddLink`, `UploadAttachment`, `AddTaskCheckpoint`, `AddTaskSummary` and `AnswerRefinementQuestion`; a new entry cannot overwrite another, and a new comment must not reject a concurrent move. They still bump the version and make earlier ETags stale. Operations on other resources (users, AI provider, projects, teams) use no ETags. The application read model must surface the shadow `Version`; no migration is needed.

## Options considered

- `If-Match` on every task operation: rejected, a comment would force a reload of the card.
- Version in the body: rejected, R8 specifies ETag/If-Match and HTTP caching semantics.
- No concurrency control: rejected, silent lost updates on the board.

## Consequences

Clients re-read the task after a 412. Every board card carries `version`, and the ETag is `"<version>"`, so a drag sends `If-Match` straight from the card without a `GetTask` first; a board a few seconds old can still be stale and then gets 412. Needs confirmation by Pablo (hence Proposed).

## Amendment (2026-12-13, PostgreSQL)

The shadow `Version` is no longer a `rowversion`: it is PostgreSQL's `xmin` ([ADR 0154](0154-postgresql-xmin-concurrency.md)). The
headers, the status codes and the numeric form of the `ETag` do not change. The number is opaque: clients compare it for equality only.
