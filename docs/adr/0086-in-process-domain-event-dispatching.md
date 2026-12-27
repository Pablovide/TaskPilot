# ADR 0086 - In-process domain event dispatching

- Status: Accepted (amended by [0159](0159-post-commit-messages-of-in-process-handlers.md): a handler may add a message to `IPostCommitMessages`; it still never publishes)
- Date: 2026-11-23
- Implements: A2, C4 of task 3.4 (`docs/orchestration/attachments-activity/contract.md`)
- Relates to: [0018](0018-domain-events-then-in-process-handlers.md), [0028](0028-domain-event-dispatcher.md), [0066](0066-contracts-and-impl-project-split.md)

## Context

ADR 0018 and 0028 decided that aggregates raise domain events, `EfUnitOfWork` collects them and an `IDomainEventDispatcher` hands them
to in-process handlers inside the unit of work. Until now the dispatcher was a no-op, because no handler existed. Task 3.4 needs
handlers (the activity history), so the dispatcher becomes real and the questions ADR 0028 left open are settled here.

## Decision

- **Same transaction.** `InProcessDomainEventDispatcher` (Infrastructure.Impl, scoped) runs inside the dispatch loop of
  `EfUnitOfWork.SaveChangesAsync`, before the single `DbContext.SaveChangesAsync`. A handler writes through the repositories of the
  CURRENT scope (it resolves handlers from the scope's `IServiceProvider`), so its new rows are saved with the aggregate in one
  transaction. The Worker registers the same dispatcher (`AddDomain` and `AddInfrastructure`), so events raised there are handled too.
- **Order.** Events are handled in the order received. For one event, `IEnumerable<IDomainEventHandler<TRuntimeType>>` is resolved
  from the scope and the handlers are awaited one after another in **registration order**, which is the deterministic order of the
  assembly scan (full type name, ordinal). The handler list is looked up by the **runtime** type of the event (the collection is typed
  `IDomainEvent`); the closed generic types are built once per event type and cached.
- **Handler result.** `IDomainEventHandler<T>.HandleAsync` returns `Task<Result>`. A **failed `Result`** is a business failure: the
  dispatcher logs a Warning with the event type, the handler type and the error code (never the payload) and goes on with the next
  handler. An **exception** propagates: the dispatch loop stops, `EfUnitOfWork` saves nothing and the events stay on the aggregates
  (as ADR 0028 already described for a failing dispatch).
- **Idempotency.** `EfUnitOfWork` never dispatches the same event instance twice (it keeps a reference set across its rounds), and
  handlers only add new entries and must not re-raise the event they handle. The dispatcher itself keeps no state between calls.
  Rejected: de-duplicating inside the dispatcher (a second mechanism for a guarantee the loop already gives).
- **Registration by assembly scan.** `AddDomain` calls `AddDomainEventHandlers(assembly)` (Domain.Impl), which registers every
  non-abstract, non-generic class of the Domain.Impl assembly that implements `IDomainEventHandler<>`, once per closed interface, as
  scoped, ordered by full type name (ordinal). The helper takes the `Assembly` so tests scan their own. Rejected: a registration call
  per handler (forgettable), and a scanning package such as Scrutor (no new packages).
- **Not here.** Integration messages (RabbitMQ, `IAgentRunDispatcher`) stay published by the caller after the save, never from a
  handler (messaging.md). No handler queues agent runs in this task.

## Consequences

- A handler bug that throws makes the user's write fail with a 500 and nothing is saved: activity history can never silently diverge
  from the data, at the price that a broken handler blocks writes.
- Handler order depends on type names; WS1 names handlers so that independence does not matter (each writes one entry).
- A handler that mutates an aggregate and raises another event is still allowed by `EfUnitOfWork` (up to 10 rounds).
