# ADR 0039 - Optimistic concurrency with ETag and If-Match

- Status: Proposed
- Date: 2026-10-22

## Context

Several people (and the agent) edit the same card. Last-write-wins would silently undo a move or reassignment. Every aggregate root already has a `Version` rowversion concurrency token (docs/db/schema.md), a shadow property.

## Decision

Task responses carry `ETag` (the encoded `Version`). Operations that change the task's own fields (`UpdateTask`, `MoveTask`, `PromoteTask`, `BlockTask`, `UnblockTask`, `AssignTask`) require `If-Match`: 428 when missing, 412 on mismatch. Child-collection operations (comments, links, attachments) do not require it, so a new comment never rejects a concurrent move, but they bump the version and make earlier ETags stale. The application read model must surface the shadow `Version`; no migration is needed.

## Options considered

- `If-Match` on every task operation: rejected, a comment would force a reload of the card.
- Version in the body: rejected, R8 specifies ETag/If-Match and HTTP caching semantics.
- No concurrency control: rejected, silent lost updates on the board.

## Consequences

Clients re-read the task after a 412. The board payload has no per-card ETag, so a client takes the ETag from `GetTask` (or from the last mutation response) before mutating. Needs confirmation by Pablo (hence Proposed).
