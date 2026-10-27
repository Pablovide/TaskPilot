# ADR 0059 - RabbitMQ infrastructure adapter and topology

- Status: Accepted
- Date: 2026-10-27

## Context

TaskPilot publishes agent-run wake-up notices after persistence commits. The Domain owns the `IAgentRunDispatcher` port and messaging contract; RabbitMQ client types must stay in Infrastructure.

## Decision

Infrastructure owns the RabbitMQ connection, topology declaration, and dispatcher. The adapter declares a durable direct exchange, durable work queue, dead-letter exchange and queue, and binds the queues using `AgentMessaging`. It publishes persistent JSON messages as mandatory deliveries and enables publisher confirmation tracking. A lazy shared connection is used by the host.

## Options considered

- Put RabbitMQ calls in the API and Worker: rejected because it duplicates topology and couples hosts to the broker client.
- Keep the no-op dispatcher: rejected because it would silently discard queued work.

## Consequences

The API publishes only after the caller commits. Broker failures propagate so callers can apply their existing failure handling; publisher confirms make broker acceptance observable. Both hosts need the same broker configuration.
