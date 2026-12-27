# ADR 0159 - Messages of in-process handlers are published after the commit by a unit-of-work decorator

- Status: Accepted
- Date: 2026-12-27
- Amends: [0029](0029-publish-after-commit.md), [0086](0086-in-process-domain-event-dispatching.md) and
  [0106](0106-repository-api-operations.md) (who publishes after the commit)
- Relates to: [0026](0026-sweep-instead-of-outbox.md), [0103](0103-repository-link-rules-and-sync-state.md)

## Context

Integration messages leave only after the commit (ADR 0029), and until now the service that saved also published. An in-process
handler runs inside the save, so it cannot publish, and its caller does not know that it wants to. `messaging.md` left this open.
Queuing a repository sync when a task is done needs an answer.

## Decision

- **Port.** `IPostCommitMessages` (Domain.Contracts, `Common/Messaging`, scoped) has one `Add` per message contract: `SyncRepository`,
  `DeleteRepositoryClone`, `RunAgentRun`. Any handler can inject it.
- **Decorator.** `PostCommitUnitOfWork` wraps `EfUnitOfWork`, which does not change. `IUnitOfWork` and `IOptimisticUnitOfWork` resolve to
  the same scoped decorator, so every save in the Api and the Worker goes through it.
- **After a commit** the messages are taken, cleared and then published in order. A later save cannot publish them again.
- **Without a commit** they are dropped: the save throws (the exception is rethrown), returns a failure, or `DiscardChanges` is called.
- **Publishing** does not use the request token and has a limit of 2 seconds for all messages of a save. A publish that ignores its token
  is abandoned at the limit.
- **A failed publish** is a Warning with the message type and the exception type, without the exception text or the payload. It never
  changes the result of the save, and the remaining messages are still tried while time is left.
- **Existing call sites stay.** `ProjectRepositoryService` and the agent services keep publishing themselves: they need the outcome (the
  `NetworkError` on the link, the answer with the run).

## Options considered

- Publish inside `EfUnitOfWork`: rejected, it mixes persistence with the broker, and a decorator can be tested without a database.
- An EF `SaveChangesInterceptor`: rejected, it does not see the `Result` of the optimistic saves nor `DiscardChanges`.
- A transactional outbox: rejected again (ADR 0026). It needs a table and a relay, and both messages in use can already recover.
- Collect delegates instead of messages: rejected, a test of a handler could not see what it asked for.
- `Add(object)`: rejected, an unknown message type would only fail at run time.

## Consequences

- A lost message is not retried. A repository link stays Queued until the stale rule lets the next request queue it again (ADR 0103); a
  Queued run is found by the sweep. A new message type needs a recovery of its own before it uses the collector.
- A broken broker adds at most 2 seconds to a request whose handlers added a message, and nothing to the others.
- If the request is cancelled while the database commits, the save throws although the row may be stored. The message is dropped then,
  and the same recovery applies.
- The save is the commit because nothing opens an explicit transaction. Code that adds one must publish after that transaction
  instead.
- A new message contract needs a new `Add` overload.
