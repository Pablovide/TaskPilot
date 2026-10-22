# ADR 0042 - Agent work is asynchronous: 202 Accepted and polling

- Status: Accepted
- Date: 2026-10-22

## Context
Agent runs take seconds to minutes and run in the Worker behind RabbitMQ (ADR 0003). An HTTP request cannot wait for them.
Decision R7 fixes the behavior; this ADR records the concrete contract of the agents module.

## Decision
Every operation that queues an `AgentRun` (`QueueAnalystRun`, and the reassignment to the agent in the tasks module) returns
`202 Accepted` with `Location: /api/v1/agent-runs/{runId}` and the `AgentRun` resource. Clients poll `GET /agent-runs/{runId}`
until `status` is terminal (Succeeded, Failed, Escalated, Cancelled); the response carries `Retry-After` while the run is
Queued or Running. Escalation is read from `status`, `escalationKind` and `failureReason`. `AgentRun` (module agents) is the
single run schema other modules link to. Live updates over SignalR are a Should item and outside this contract.

## Options considered
- Synchronous request with a long timeout: rejected, ties up the API and breaks on proxy timeouts.
- Webhook or callback URL: rejected, the only client is the web app.
- Server-sent events or SignalR only: rejected as the sole mechanism; polling works without extra infrastructure.

## Consequences
Clients implement polling with backoff. The run is created in the same unit of work as the queueing, so a `202` always has a
readable run. A lost message is repaired by the sweep (ADR 0026).
