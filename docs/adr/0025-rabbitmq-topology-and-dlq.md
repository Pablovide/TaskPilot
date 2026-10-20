# ADR 0025 - RabbitMQ topology and dead-letter queue

- Status: Accepted
- Date: 2026-10-20

## Context
Agent runs need durable asynchronous dispatch and bounded poison-message handling (D7).

## Decision
Use a durable direct exchange `taskpilot.agents`, durable queue `agent-runs`, routing key `agent-runs`, persistent JSON messages,
prefetch 1, manual acknowledgement, and durable dead-letter queue `agent-runs.dlq`.

## Options considered
- Transient topic exchange: rejected because it does not express this single route and loses durability.
- Requeue every failure: rejected because poison deliveries can loop indefinitely.

## Consequences
The broker adapter must declare topology consistently and route exhausted deliveries to the DLQ.
