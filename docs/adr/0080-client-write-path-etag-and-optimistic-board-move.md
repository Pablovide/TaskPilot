# ADR 0080 - Client write path: ETag and If-Match, optimistic board move, error mapping

- Status: Accepted
- Date: 2026-11-19
- Implements: [0039](0039-optimistic-concurrency-etag-if-match.md) (EditComment needs If-Match), [0054](0054-tailwind-v4-tokens-no-arbitrary-values.md) (no new packages except dnd-kit by the lead)
- Relates to: ADR 0016, 0017, 0069, 0071 (domain rules the server enforces)

## Context

Task 3.3 adds every task write to the web client (move, reorder, create, edit, assign, block, comment). The API requires `If-Match` on
all task writes except CreateTask and AddComment (conventions section 6), answers 412 before domain rules, and bumps the task version on
comment writes too. The board must feel instant while the server stays the authority.

## Decision

- **One request layer.** `request` in `lib/api/client.ts` keeps its 401 refresh/retry for every write and accepts any `Content-Type`
  (merge patch) and `If-Match` through the request init, so the retry sends the same headers and body. `requestWithEtag` also returns the
  response `ETag`. Request functions carry the contract operationId in a trailing comment.
- **ETag capture.** `getTask` returns `Task & { etag }` (raw header, e.g. `"42"`); every task-returning write does the same. The board
  card's `version` is the same number: `etagFromVersion(version)` / `versionFromEtag(etag)` live next to `request`, nowhere else. The
  detail cache holds the latest ETag, so hooks fall back to it when the caller passes none.
- **Optimistic board move** (`useMoveTask`). One entry point for cross-column (MoveTask) and same-column (UpdateTask `{ position }`).
  `onMutate` cancels board queries, snapshots, applies the pure `moveCardInBoard`; `onError` restores the snapshot; `onSuccess` writes the
  response ETag into the card version (a second drag of the card does not 412) and the task into the detail cache; `onSettled`
  invalidates the task and, once no other move is in flight, the board. One in-flight move per card (`pendingIds`). Position comes
  from `positionAt` (fractional index, top rule `first / 2` when positive else `first - 1`); a gap below 1e-9 sends no position
  cross-column and skips the request plus refetches same-column; no renumbering. Done never sends a position.
- **Comments.** AddComment and EditComment bump the task version: their `onSuccess` returns the invalidation promise so the mutation
  stays pending until the task is refetched and the next If-Match is fresh.
- **Error mapping.** `describeWriteError` returns `{ kind, message, fieldErrors }`: 412 `precondition` with the fixed sentence "This task
  changed since you opened it. Review the latest version and try again."; 409 `conflict` with the server `detail`; 404 `notFound`; 400
  `validation` through `toProblemView`; a fetch `TypeError` `network` with a retry hint. Screens show it, they do not reword it.
- **No duplicated server rules.** `lib/board/transitions.ts` mirrors `TaskTransitions.ForDrag` only to give feedback while dragging (and
  the "requires score / assignee" hint). The client never decides an outcome: any 409/400 from the server rolls back and shows its detail.
- Pure board modules import only types so the Playwright runner can load them without a page.

## Options considered

- Optimistic update without a snapshot (inverse move on error): rejected, a refetch or a second move in between makes the inverse wrong.
- Always refetch instead of writing the response version: rejected, a quick second drag would send a stale If-Match and get a 412.
- Client-side renumbering when positions collide: rejected, it multiplies writes and races with other users (K8, ADR 0071 keep the server simple).

## Consequences

The board can briefly show an order the server then corrects; the settle refetch makes it converge. `If-Match` falls back to an empty value
when no ETag is known, which the server answers with 428. `transitions.ts` must be kept in step with `TaskTransitions.cs` by hand; the
server stays correct either way.
