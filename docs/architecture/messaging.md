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
    Queue -. rejected without requeue .-> DLQ[Durable queue: agent-runs.dlq]
```

The exchange, queue, dead-letter queue, and routing key are defined by `AgentMessaging`.

## Dispatch sequence

```mermaid
sequenceDiagram
    participant Caller
    participant UoW as IUnitOfWork
    participant DB as AgentRun row
    participant Events as IDomainEventDispatcher
    participant Broker as IAgentRunDispatcher
    Caller->>UoW: SaveChangesAsync
    UoW->>DB: commit aggregate changes
    UoW->>Events: DispatchAsync(events)
    Events->>Broker: DispatchAsync(AgentRunId, Attempt)
    Broker->>Broker: publish persistent RunAgentRun JSON
    Note over UoW,Broker: Required integration: dispatch events before clearing them; publish only after successful commit.
```

### Consumer idempotency

| Status at delivery | Decision | Consumer behavior |
|---|---|---|
| Queued | Start | Start the run using the database state |
| Running | InterruptThenStart | Interrupt the stale execution, then start if attempts remain |
| Succeeded, Failed, Escalated, Cancelled | Ignore | Acknowledge duplicate/obsolete notice |
| Queued or Running at/over max attempts | DeadLetter | Reject without requeue to the DLQ |

The decision policy is pure and receives attempt limits as parameters; it does not depend on persistence or broker types.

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

## Failure matrix

| Failure | Recovery |
|---|---|
| Worker crashes before ack | Broker redelivers; the status/attempt policy ignores terminal runs or recovers Running runs |
| Publish lost after database commit | Startup/periodic sweep finds old Queued row and republishes |
| Duplicate delivery | Terminal state is ignored; duplicate while Running triggers interrupt then start under the run limits |
| Poison message or attempts exhausted | Reject without requeue; broker routes message to `agent-runs.dlq` |

## Unit of work integration design

`IDomainEventDispatcher` dispatches the `IDomainEvent` collection in-process as part of unit-of-work persistence. Handlers may
update aggregates and record further events; all resulting state must commit atomically before external integration messages
are published. `IAgentRunDispatcher` is the Domain-owned port; the Worker/Infrastructure adapter declares topology and publishes
the persistent JSON contract. No RabbitMQ or EF types enter Domain.

**Request to lead:** update `EfUnitOfWork.SaveChangesAsync` to collect domain events from tracked aggregate roots, call the
`IDomainEventDispatcher` before clearing any events, save handler-produced changes within the same transaction, commit, then
publish integration dispatches only after commit. If dispatch/commit fails, preserve or restore collected domain events; clear
them only after successful persistence and dispatch bookkeeping. Add DI registration and transaction/error semantics in the
lead-owned Infrastructure files. This workstream does not edit `EfUnitOfWork.cs`.
