# ADR 0160 - Every move to Done queues a repository sync

- Status: Accepted
- Date: 2026-12-27
- Amends: [0127](0127-agent-handover-service.md) (the repository check of the hand-over; the retry of ADR 0141 uses the same one)
- Relates to: [0103](0103-repository-link-rules-and-sync-state.md), [0104](0104-repository-sync-queue-and-messages.md),
  [0159](0159-post-commit-messages-of-in-process-handlers.md)

## Context

When a task reaches Done, its work may have been merged into the linked repository. A repository context read immediately after
completion should see that state. The sync has to be triggered in the same unit of work as the task move, while the message must
leave only after the commit. The project link has its own concurrency token, so a concurrent sync or link write can conflict with
the task move's save.

## Decision

- `QueueRepositorySyncOnTaskDone` handles `TaskStatusChanged` only when `To` is Done. It loads the task's project. A missing task or
  project, an archived project, or a project without a repository link is a successful no-op.
- A Queued or Syncing link that is not stale is coalesced: the handler makes no write and adds no message. Every other link state,
  including a stale Queued or Syncing link, is marked Queued with `Project.MarkSyncQueued` and adds `SyncRepository` to the
  `IPostCommitMessages` collector with the event's time.
- The handler does not save or publish. The unit-of-work decorator publishes after a successful commit under ADR 0159. A publish
  failure does not fail the task move; the link remains Queued and the stale rule allows a later retry.
- Coalescing is the only throttle. The HTTP rate limit on `SyncProjectRepository` does not apply to this internal trigger. Several
  tasks closed while a sync is pending produce one sync.
- A link without a credential is queued because it may point to a public repository. If the host requires credentials, the Worker
  records the failure for the project settings screen; the task move still succeeds.
- `RepositorySyncTiming.StaleAfter` is used with the event's `OccurredAt` as the current time. Reopening Done to ToDo or Backlog
  does not trigger a sync.
- If saving the task and project link returns `Concurrency.PreconditionFailed`, `MoveAsync` discards and retries the full guarded
  move up to three attempts with the same expected task version. A task whose version changed still gets 412 at the guard. If all
  three saves conflict, the move returns 412 rather than the append-only 409.
- The hand-over and the retry need one successful sync of the link (`HasSuccessfulSync`), not a last sync in state Succeeded. With the
  old check, closing any task refused both for every other task of the project until the sync ended, and after a failed sync until a
  later one succeeded. The analyst and the pipeline already used `HasSuccessfulSync`, and the clone of the last success stays readable.

## Options considered

- Keep the strict check of the hand-over and the retry: rejected because a sync the user did not ask for would block agent work.

- Save the link in a separate unit of work after the task move: rejected because the task could commit Done while the sync queue
  write fails, splitting one requested operation into two outcomes.
- Apply the HTTP `SyncProjectRepository` rate limit to Done moves: rejected because it could make completing work depend on a
  caller-specific quota. Coalescing already limits a pending link to one sync.
- Publish directly from the handler: rejected because the handler runs before commit and the message could start work for a move
  that later rolls back. The collector from ADR 0159 provides the required after-commit behavior.
- Add `RepositorySyncRequested` to task activity: blocked by C2 in the batch contract. The activity enum check constraint requires
  a migration, which this workstream is not allowed to add.

## Consequences

- A lost broker message leaves the link Queued. The stale rule makes the next Done move or explicit sync request eligible to queue
  it again.
- A Done move that finds the link Syncing is coalesced even if that sync has already fetched. Work merged after the fetch arrives with
  the next Done move or "Sync now".
- The move is saved on the request token. If the client disconnects while the database commits, the link can stay Queued without a
  message until it is stale (ADR 0159 accepts this); agent work continues on the last successful sync meanwhile.
- An agent run can start on a clone that is one sync behind.
- Done moves have no new HTTP rate limit and may take up to the collector's existing publish bound after the commit. Broker failure
  does not change the result of the move.
- The activity timeline does not yet show that the sync was requested because the corresponding activity type is blocked by C2.
