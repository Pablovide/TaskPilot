# ADR 0060 - Agent-run consumer slice behavior

- Status: Accepted
- Date: 2026-10-27

## Context

The walking skeleton connects RabbitMQ to the Worker before agent execution logic exists. Duplicate and obsolete notices must not be mistaken for agent execution.

## Decision

The consumer deserializes the message, loads the authoritative `AgentRun` row by id, logs its id, message attempt, and stored status, and acknowledges a known run. Invalid or unknown deliveries are rejected without requeue and routed to the DLQ. It does not change the run or invoke agent logic. Prefetch is one and acknowledgements are manual.

## Options considered

- Start or interrupt the run from the consumer: rejected for this slice because no agent runner exists and D9 limits the consumer to loading, logging, and acknowledging.
- Requeue invalid or unknown messages: rejected because these deliveries cannot be repaired by retrying and would loop indefinitely.

## Consequences

This provides a working broker connection and poison-message handling without claiming to execute agent work. The stored row remains the source of truth; delivery-decision execution is deferred until the runner is implemented.
