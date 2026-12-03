# ADR 0104 - Repository sync queue and messages

- Status: Accepted
- Date: 2026-11-30

## Context
Only the Worker runs Git. The Api must ask it to sync a link and to delete the clone of an unlinked one (G4, G5), over the
existing RabbitMQ topology (ADR 0025, 0059), publishing only after the commit (ADR 0029). G5 leaves the shape of the delete
request to the architect.

## Decision
- One durable queue `repository-sync` with the dead-letter queue `repository-sync.dlq`, routing key `repository-sync`, on the
  existing direct exchange `taskpilot.agents` and its dead-letter exchange `taskpilot.agents.dlx`. The queue declares
  `x-dead-letter-exchange` and `x-dead-letter-routing-key`, like `agent-runs`. `RabbitMqConnection` declares it, so Api and Worker
  agree whichever starts first.
- Two message contracts on that queue: `SyncRepository { ProjectId, LinkId, RequestedAt }` and
  `DeleteRepositoryClone { ProjectId, LinkId }`. The AMQP basic property `type` carries `SyncRepository` or
  `DeleteRepositoryClone`. Bodies are JSON serialised like `RunAgentRun` (ids are `{ "Value": "<guid>" }`). Messages are
  persistent, mandatory and publisher-confirmed. They carry ids only: no URL, branch or credential.
- `IRepositorySyncDispatcher` (Domain) has one `DispatchAsync` overload per message; Infrastructure implements it.
- The consumer (prefetch 1, manual ack) reads `type`. An unknown type or an unreadable body is rejected without requeue and goes
  to the dead-letter queue. A recorded business failure or a stale link id is acknowledged.

## Options considered
- One message with an `intent` field: rejected, it needs fields that only one intent uses and a body that must be parsed before
  its shape is known.
- A second queue for deletes: rejected, a delete could overtake the sync that was queued before it, and it doubles the topology.
- A new exchange for repository messages: rejected, G4 asks for the existing topology; a routing key separates the traffic.

## Consequences
- With one worker instance and prefetch 1, a delete is handled after the syncs queued before it. Several instances are a
  documented limitation (G5); a lost delete is covered by the sibling cleanup of the next successful sync (C12).
- `type` survives dead-lettering, so a dead message can be told apart.
- There is no outbox and no sweep for this queue. A publish that fails after the commit throws to the caller and leaves the link
  `Queued`. `SyncProjectRepository` does not queue a link that is already `Queued` or `Syncing` (G4), so the application service
  must say how such a link recovers.
- `RabbitMqConnection` offers one shared channel. A consumer that shares it also shares its dispatch order with the agent-run
  consumer, so a long clone could delay agent-run deliveries; the Worker has to keep the two apart.
