# ADR 0003 - Separate Worker host and RabbitMQ for long work

- Status: Accepted
- Date: 2026-10-20

## Context

Agent runs are long-running work and should not occupy synchronous API requests. The repository has a separate Worker host; the messaging design is defined by D7.

## Decision

Use Worker as a distinct host for agent consumers, with RabbitMQ as the planned transport for long work. RabbitMQ runs as the `rabbitmq` service in docker-compose; its client adapters are built later. (D3, D7)

## Options considered

- Run agents inside the Api process (hosted service or fire-and-forget task): rejected because an LLM pipeline lasts minutes; it would die with every Api restart and compete with request threads.
- Database polling queue only: rejected because no push delivery, no back-pressure per consumer and no dead-lettering without extra code.
- Cloud queue (Azure Service Bus / SQS): rejected because the project must run locally in docker compose without cloud accounts.

## Consequences

The Api and the Worker scale and fail independently and share Domain and Infrastructure. RabbitMQ is an extra service to operate; it is already defined in `docker-compose.yml` (`rabbitmq`), while the publisher and consumer adapters are built in task 2.7. Topology and failure handling: ADRs 0025-0029.
