# Messaging and agent run dispatch

The `AgentRun` row is authoritative. RabbitMQ messages are persistent wake-up notices containing only the run ID and attempt.
The worker uses prefetch 1 and manual acknowledgements. A successful or terminal no-op delivery is acknowledged; exhausted or
invalid deliveries are rejected without requeue so RabbitMQ routes them to the DLQ.

## Topology

```mermaid
flowchart LR
    Producer[Domain dispatcher] -->|persistent JSON, agent-runs| Exchange[Direct exchange: taskpilot.agents]
    Exchange --> Queue[Durable queue: agent-runs]
    Queue --> Consumer[Worker consumer, prefetch 1]
    Queue -. rejected without requeue .-> DLX[Dead-letter exchange: taskpilot.agents.dlx]
    DLX --> DLQ[Durable queue: agent-runs.dlq]
    Api[Api repository service] -->|persistent JSON, repository-sync, AMQP type SyncRepository or DeleteRepositoryClone| Exchange
    Exchange --> RQueue[Durable queue: repository-sync]
    RQueue --> RConsumer[Worker RepositorySyncConsumer, own channel, prefetch 1]
    RQueue -. rejected without requeue .-> DLX
    DLX --> RDLQ[Durable queue: repository-sync.dlq]
    Exchange -->|agent-deliveries| DQueue[Durable queue: agent-deliveries]
    DQueue --> DConsumer[Worker AgentDeliveryConsumer, own channel, prefetch 1]
    DQueue -. rejected without requeue .-> DLX
    DLX --> DDLQ[Durable queue: agent-deliveries.dlq]
```

The exchange, queue, dead-letter queue, and routing key are defined by `AgentMessaging`; the repository queue, its dead-letter
queue and the two message types by `RepositoryMessaging` (ADR 0104); the delivery queue by `AgentDeliveryMessaging`. All queues dead-letter through the exchange
`taskpilot.agents.dlx` with their own routing key.

Repository sync uses the same direct exchange and retry/DLQ conventions, on its own durable queue. The worker uses prefetch 1
and manual acknowledgements. The two contracts share the queue; the AMQP `type` property selects the handler (ADR 0104).

| Queue | Dead-letter queue | Message type | Purpose |
|---|---|---|---|
| `repository-sync` | `repository-sync.dlq` | `SyncRepository { ProjectId, LinkId, RequestedAt }` | Clone or fetch the linked repository and update its snapshot |
| `repository-sync` | `repository-sync.dlq` | `DeleteRepositoryClone { ProjectId, LinkId }` | Remove the local clone after unlink |
| `agent-deliveries` | `agent-deliveries.dlq` | `DeliverAgentRun { DeliveryId, Attempt }` | One attempt to deliver a run to Git ([agent-delivery.md](state-machines/agent-delivery.md)) |

Link, update (when URL, branch, or credential changes), and explicit sync requests save their unit of work before publishing.
A task moved to Done queues a sync as well, through the after-commit collector below ([git.md](git.md)).
Business failures are persisted as a fixed sanitized status and acknowledged; transient infrastructure failures use the normal
retry policy and eventually the DLQ. Unlike agent runs, there is no periodic repository-sync sweep; a publish lost after commit is
recovered by the stale rule instead (ADR 0103 amendment): a `Queued` or `Syncing` state older than the sync timeout plus a margin is
reported as `syncStale` and the next Sync queues again. The consumer handles one delivery at a time per process, also across
resubscriptions (review 2 R2-01).

### Agent deliveries (ADR 0168)

The `AgentDelivery` row is authoritative and the message only names one attempt of it. Unlike for a run, the `Attempt` of the message
counts: another number means an old message.

| Delivery when the message arrives | Consumer behavior |
|---|---|
| Open, same attempt, not started | Run the attempt; acknowledge when it ended with a result |
| Open, same attempt, already started | Its worker is gone: start the next attempt with a new message, or stop as `Interrupted` after three in a row |
| Another attempt, or not open | Acknowledge, change nothing |
| Unknown id, or an invalid payload | Reject to the DLQ |

An exception is tried again after 5 and 10 seconds in the same process; after three passes the message goes to the DLQ and the sweep
recovers the delivery. When the Worker stops, the message stays unacknowledged and the delivery stays open. `AgentDeliverySweeper` runs at
start-up and every `Agents__Sweep__IntervalSeconds`. It starts the next attempt of each open delivery that has not changed for
`AgentDeliveryTiming.StaleAfter`.

## Dispatch sequence

```mermaid
sequenceDiagram
    participant Caller
    participant Post as IUnitOfWork (PostCommitUnitOfWork)
    participant UoW as EfUnitOfWork
    participant Events as IDomainEventDispatcher
    participant DB as PostgreSQL
    participant Pending as IPostCommitMessages
    participant Broker as RabbitMQ dispatchers
    Caller->>Post: SaveChangesAsync
    Post->>UoW: SaveChangesAsync
    UoW->>Events: DispatchAsync(events) until no new events
    Events->>Pending: a handler adds a message (optional)
    UoW->>DB: one SaveChanges (aggregates + handler changes)
    UoW->>UoW: ClearDomainEvents
    UoW-->>Post: saved
    Post->>Pending: take and clear
    Post->>Broker: publish the handlers' messages (at most 2 s in total)
    Post-->>Caller: saved
    Caller->>Broker: DispatchAsync(AgentRunId, attempt)
    Note over Post,Broker: Nothing is published before the commit. Handlers use the collector, services that need the publish outcome call the dispatcher themselves.
```

### Consumer idempotency

| Status at delivery | Decision | Consumer behavior |
|---|---|---|
| Queued | Start | Start the run using the database state |
| Running | InterruptThenStart | Interrupt the stale execution, then start if attempts remain |
| Succeeded, Failed, Escalated, Cancelled | Ignore | Acknowledge duplicate/obsolete notice |
| Queued or Running at/over max attempts | DeadLetter | Mark the run Failed (`Interrupt` when Running), then reject without requeue to the DLQ |

The decision policy is pure and receives attempt limits as parameters; it does not depend on persistence or broker types.

DECISION: the `attempt` fed to `AgentRunDeliveryDecision` is the stored `AgentRun.Attempt`, not the `Attempt` carried by the message (that one is the value at publish time and is informational only). Using the row keeps `Interrupt` followed by `Start` consistent with `RunLimits.MaxAttempts`.

## Sweep recovery

```mermaid
sequenceDiagram
    participant Worker
    participant Runs as IAgentRunRepository
    participant DB
    participant Broker as IAgentRunDispatcher
    Worker->>Runs: query stale Queued and heartbeat-expired Running runs
    Runs->>DB: read source-of-truth rows
    DB-->>Runs: candidates
    Runs-->>Worker: candidates
    loop each candidate
      Worker->>Worker: Interrupt Running run, when required
      Worker->>Runs: persist recovery transition
      Worker->>Broker: publish Queued run id and attempt
    end
```

Run the sweep at Worker startup and every configured interval. Re-publish Queued runs older than `QueuedOlderThan`; interrupt
Running runs whose heartbeat is older than `HeartbeatTimeout`, then dispatch their queued state. `AgentRunSweepOptions` carries
these values without binding Domain to host configuration.

BUILT (task 3.6, ADRs 0113 and 0116): `AgentRun.LastHeartbeatAt` is written by the executor every `Agents__HeartbeatSeconds` (default 15) while Running (set by `Start`, cleared by `Interrupt`); `IAgentRunRepository.GetStaleAsync(queuedBefore, heartbeatBefore, max)` returns Queued runs older than `QueuedOlderThan` and Running runs whose `coalesce(LastHeartbeatAt, StartedAt)` is older than `HeartbeatTimeout`, oldest first, over the index `(Status, QueuedAt)`. The hosted `AgentRunSweeper` runs at start-up and every `Agents__Sweep__IntervalSeconds` (defaults: interval 60 s, queued 120 s, heartbeat 60 s): it re-publishes stale Queued runs with their attempt, `Interrupt`s stale Running runs (back to Queued and re-published, or Failed "Worker interrupted too many times." at `MaxAttempts`) and cancels a stale Running run that carries a cancellation request. Each run is handled in its own unit of work and published after commit; the attempt check of the executor makes a duplicate publish a no-op. Accepted noise (3.6 review 1 R1-08): a run still Queued behind a long run (prefetch 1, up to `Agents__RunTimeoutSeconds`) is re-published on every sweep once older than `QueuedOlderThan`, so it can collect a dozen duplicate notices; each is acked as a no-op. Limitation: safe with one Worker instance; several Workers could both sweep the same run (the attempt check bounds the damage to a wasted delivery), a distributed lock is future work.

A filtered unique index on `AgentRuns(TaskItemId) WHERE Status IN (Queued, Running)` enforces one active run per task (ADR 0044); the Api maps its violation to `Agents.RunAlreadyActive`.

## Failure matrix

| Failure | Recovery |
|---|---|
| Worker crashes before ack | Broker redelivers; the status/attempt policy ignores terminal runs or recovers Running runs |
| Publish lost after database commit | Startup/periodic sweep finds old Queued row and republishes |
| Duplicate delivery | Terminal state is ignored; duplicate while Running triggers interrupt then start under the run limits |
| Poison message or attempts exhausted | Reject without requeue; broker routes message to `agent-runs.dlq` |
| Worker crashes during a delivery | Broker redelivers; the next attempt finds the commit and the pull request that already exist ([crash points](state-machines/agent-delivery.md#crash-points)) |
| Delivery message lost after the commit | The delivery sweep starts the next attempt once the delivery is stale |

## Unit of work integration design

`IDomainEventDispatcher` dispatches the `IDomainEvent` collection in-process as part of unit-of-work persistence. Handlers may
update aggregates and record further events; all resulting state commits atomically before external integration messages
are published. `IAgentRunDispatcher` is the Domain-owned port; the Worker/Infrastructure adapter declares topology and publishes
the persistent JSON contract. No RabbitMQ or EF types enter Domain.

**Implemented in `EfUnitOfWork`** (lead, task 2.4): it collects events from tracked aggregate roots, calls `IDomainEventDispatcher`
repeatedly until no new event appears (cap `MaxDispatchRounds = 10`, then `InvalidOperationException`), saves once, and only then clears the
events. If dispatch or save throws, events stay on the aggregates; the scoped `DbContext` of a failed unit of work must be discarded,
because a retry would dispatch the same events again. The loop never dispatches the same event instance twice (reference set across
rounds), which is what makes handlers idempotent per event instance (ADR 0086, 0089).

DECISION: integration messages are never published inside `EfUnitOfWork` or by a handler, because both run before the commit. There
are two ways to publish after it:

- **A service that needs the outcome** calls the dispatcher itself once the save has returned (`ProjectRepositoryService` records a
  failed publish on the link; the agent services answer with the run). These call sites did not move to the collector.
- **An in-process handler** adds the message to `IPostCommitMessages`.

### After-commit collector (ADR 0159)

`IPostCommitMessages` (Domain.Contracts, scoped) accepts `SyncRepository`, `DeleteRepositoryClone`, `RunAgentRun` and
`DeliverAgentRun`.
`PostCommitUnitOfWork` decorates `EfUnitOfWork`; `IUnitOfWork` and `IOptimisticUnitOfWork` both resolve to it.

| Moment | What happens to the collected messages |
|---|---|
| The save commits | Taken and cleared, then published in order, so a second save never publishes them again |
| The save throws or returns a failure | Dropped; an exception is rethrown |
| `DiscardChanges` | Dropped together with the changes |
| A publish fails or takes too long | A Warning with the message type and the exception type; the result of the save does not change |

Publishing does not use the request token, so a client that disconnects after the commit loses no message. All messages of one save
share a limit of 2 seconds, which is the most a broken broker can add to a request. A lost message is not retried: whoever adds one
relies on an existing recovery, the stale rule for a repository sync (ADR 0103) or the sweep for a Queued run or an open delivery.

## In-process dispatcher and handlers (task 3.4, ADR 0086 and 0089)

The dispatcher is real: `InProcessDomainEventDispatcher` (Infrastructure.Impl, scoped; `NoOpDomainEventDispatcher` is gone). For each
event, in the order received, it resolves every `IDomainEventHandler<TEvent>` of the event's **runtime type** from the current DI
scope and awaits them one after another. Handlers share the scope's `DbContext`, so what they add is saved by the same `SaveChanges`
as the aggregate. `AddDomain` registers every concrete handler class of the Domain.Impl assembly by scan (`AddDomainEventHandlers`); a
handler needs no DI line.

**Ordering.** Events are handled in the order the unit of work collected them (aggregate order, then raise order inside an aggregate).
Handlers of one event run in the ordinal order of their full type name. Activity entries take the event's `OccurredAt`.

**Failure semantics.**

| Handler outcome | Effect |
|---|---|
| `Result.Success()` | Next handler runs |
| `Result.Failure(error)` (business) | Logged at Warning (event type, handler type, error code, never the payload) and ignored; the unit of work still saves |
| Exception (infrastructure, bug) | Propagates; nothing is saved (`EfUnitOfWork` aborts before `SaveChanges`) |

A handler never saves, never publishes (it adds to `IPostCommitMessages`), never re-raises the event it handles and writes only what its contract says.

### Activity handlers (Domain.Impl `Tasks/Activity`)

One public sealed class per event, each writing exactly one `ActivityEntry` through `IActivityEntryRepository.AddAsync` with the
event's actor and `OccurredAt` and `TokenUsage = null`. The `data` JSON is v1 of [`docs/domain/activity.md`](../domain/activity.md),
built only by the internal `ActivityData` serializer (no content can be passed to it).

| Event | Handler | `ActivityType` | Reads besides the event |
|---|---|---|---|
| `TaskCreated` | `TaskCreatedActivityHandler` | `TaskCreated` | project (key) |
| `TaskStatusChanged` | `TaskStatusChangedActivityHandler` | `StatusChanged` | none |
| `TaskAssigned` | `TaskAssignedActivityHandler` | `Assigned` | assignee user (display name) |
| `TaskReassigned` | `TaskReassignedActivityHandler` | `Reassigned` | both users (display names) |
| `TaskBlocked` | `TaskBlockedActivityHandler` | `Blocked` | none |
| `TaskUnblocked` | `TaskUnblockedActivityHandler` | `Unblocked` | none |
| `CommentAdded` | `CommentAddedActivityHandler` | `CommentAdded` | the task (reply-to of the comment) |
| `CommentEdited` | `CommentEditedActivityHandler` | `CommentEdited` | none |
| `TaskDetailsEdited` | `TaskDetailsEditedActivityHandler` | `DetailsEdited` | none |
| `AttachmentAdded` | `AttachmentAddedActivityHandler` | `AttachmentAdded` | none |
| `TaskLinkAdded` | `TaskLinkAddedActivityHandler` | `LinkAdded` | source and target task, project (target key) |
| `TaskLinkRemoved` | `TaskLinkRemovedActivityHandler` | `LinkRemoved` | same as `TaskLinkAdded` |
| `AgentDeliveryStatusChanged` | `AgentDeliveryActivityHandler` | `AgentChangesDelivered`, `AgentDeliveryFailed`, or none (not a final state) | the delivery |

Lookups never fail a write except one: a `TaskCreated` whose project cannot be loaded returns a failed Result (no entry), because the
schema requires `key`. A missing user name, comment or link target only omits the optional field. No handler exists for the agent
activity types 7-9 (tasks 3.6 and 3.7 add them with their schema rows); a test asserts the set of handlers.

Known limit: entries written in one unit of work for events with the same `OccurredAt` (for example a seeder that uses one clock
reading for several steps) tie on time, and `ListTaskActivity` breaks ties by `Id` descending; `ActivityEntryId` is a random Guid, so
that order is arbitrary. Real commands raise one event per call, so this shows only in bulk writers such as the demo seeder.
