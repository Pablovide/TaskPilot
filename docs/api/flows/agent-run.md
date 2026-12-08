# Flow: agent run (202 + polling + escalation)

Module: `docs/api/modules/agents.yaml`. State machine: `docs/architecture/state-machines/agent-run.md` (ADR 0010-0014).
Decisions: R7, R11, ADR 0042, 0044, 0045.

## Queue, poll, finish

Any operation that queues a run answers `202 Accepted` with `Location: /api/v1/agent-runs/{runId}` and the `AgentRun`
(`status: Queued`). The client polls `GetAgentRun` until `status` is terminal; `Retry-After` hints the interval.

```mermaid
sequenceDiagram
    participant Web
    participant Api
    participant Domain
    participant SQL as SQL Server
    participant RabbitMQ
    participant Worker
    participant LLM
    Web->>Api: QueueAnalystRun (or AssignTask to the agent)
    Api->>Domain: AgentRun.Queue(taskItemId, kind, tokenBudget, limits, now)
    Api->>SQL: save run
    Api->>RabbitMQ: RunAgentRun { AgentRunId, Attempt }
    Api-->>Web: 202 Accepted, Location /agent-runs/{runId}
    RabbitMQ->>Worker: RunAgentRun
    Worker->>Domain: AgentRun.Start(now)
    loop each pipeline stage
        Worker->>LLM: stage request
        LLM-->>Worker: stage output
        Worker->>Domain: AgentRun.RecordStage(stage, output, outcome, findings, usage, now)
    end
    Worker->>Domain: AgentRun.Succeed(proposal, now)
    Domain-->>Worker: AgentRunStatusChanged (Running to Succeeded)
    loop until terminal
        Web->>Api: GetAgentRun
        Api-->>Web: 200 AgentRun (Retry-After while Queued or Running)
    end
    Web->>Api: GetAgentRunProposal
    Api-->>Web: 200 ChangeProposal (read-only)
```

## Escalation

An escalated run is terminal. The run shows `status: Escalated`, `escalationKind` and `reason`; the task is flagged
blocked (every kind except `MissingContext`) or returned to Backlog with a question (`MissingContext`), by the handler of
`AgentRunStatusChanged` (D5).

```mermaid
sequenceDiagram
    participant Web
    participant Api
    participant Domain
    participant Worker
    Worker->>Domain: AgentRun.RecordStage(Reviewer, ..., Bounce, Design, usage, now)
    Domain-->>Worker: Escalated (ReviewLoopLimit), AgentRunStatusChanged
    Worker->>Domain: TaskItem.FlagBlocked(...)
    Web->>Api: GetAgentRun
    Api-->>Web: 200 AgentRun (status Escalated, escalationKind ReviewLoopLimit, reason)
    Web->>Api: GetTask
    Api-->>Web: 200 task with blocked flag
```

Retry (post-3.8, ADR 0141): `POST /agent-runs/{runId}/retry` (`RetryAgentRun`, 202 + the new run) retries the latest Failed,
Cancelled or Escalated pipeline run of a task still assigned to the agent, with an optional `additionalInstruction` added to the
task memory. It clears a block the agent set (a human-set block answers 409 `Tasks.Blocked`) and starts a fresh run (Planner
first); a task in Review moves back to Doing when the run starts (`ReturnToDoingOnRetry`). The analyst is retried with
`QueueAnalystRun` and the body `{ "mode": "retry" }` (ADR 0139).

Escalation kinds: `MissingContext`, `Blocked`, `ReviewLoopLimit`, `TestLoopLimit`, `StageLimit`, `TokenBudget`.

## Cooperative cancellation

`CancelAgentRun` flips the status at once and answers `202`. A worker in the middle of an LLM call is not interrupted; it
notices `Cancelled` before saving and discards the result (ADR 0013).

```mermaid
sequenceDiagram
    participant Web
    participant Api
    participant Domain
    participant SQL as SQL Server
    participant Worker
    Web->>Api: CancelAgentRun (POST /agent-runs/{runId}/cancellation)
    Api->>Domain: AgentRun.Cancel(by, now)
    alt Queued or Running
        Domain-->>Api: AgentRunStatusChanged (to Cancelled)
        Api->>SQL: save run
        Api-->>Web: 202 Accepted + AgentRun (Cancelled)
        Worker->>Domain: AgentRun.RecordStage(...)
        Domain-->>Worker: Agents.NotRunning (result discarded)
    else terminal
        Domain-->>Api: Agents.InvalidTransition
        Api-->>Web: 409 problem+json code Agents.InvalidTransition
    end
```

## Crash recovery (not visible to clients except `attempt`)

`Interrupt` returns a Running run to Queued while `attempt < limits.maxAttempts`, otherwise the run is Failed. Clients only
see `status` going back to `Queued` and `attempt` growing; stages already recorded are kept.
