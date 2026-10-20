# AgentRun state machine

Aggregate: `TaskPilot.Domain.Agents.Runs.AgentRun`. Statuses: `AgentRunStatus` (Queued, Running, Succeeded, Failed,
Escalated, Cancelled). Terminal states: Succeeded, Failed, Escalated, Cancelled (`IsTerminal`). Decisions: ADR 0010-0014.

## Diagram

```mermaid
stateDiagram-v2
    [*] --> Queued: Queue
    Queued --> Running: Start (Attempt++)
    Queued --> Cancelled: Cancel
    Running --> Succeeded: Succeed
    Running --> Failed: Fail
    Running --> Failed: Interrupt (Attempt >= MaxAttempts)
    Running --> Escalated: Escalate / RecordStage / AddUsage
    Running --> Cancelled: Cancel
    Running --> Queued: Interrupt (Attempt < MaxAttempts)
    Succeeded --> [*]
    Failed --> [*]
    Escalated --> [*]
    Cancelled --> [*]
```

## Transitions

Every status change raises `AgentRunStatusChanged(RunId, TaskItemId, Kind, From, To, Actor, TokenUsage, OccurredAt,
EscalationKind?)`. `EscalationKind` is set only when `To` is Escalated. Any call not listed for the current status returns
`AgentErrors.InvalidTransition` (or `NotRunning` for `AddUsage`/`RecordStage`) and raises nothing.

| Transition | Method | Event (From -> To, Actor) | Guard |
|---|---|---|---|
| (new) -> Queued | `AgentRun.Queue(taskItemId, kind, tokenBudget, limits, now)` | none | task id set, `tokenBudget > 0`, defined kind |
| Queued -> Running | `Start(now)` | Queued -> Running, Agent | status is Queued; sets `StartedAt`, `Attempt++` |
| Running -> Succeeded | `Succeed(proposal, now)` | Running -> Succeeded, Agent | Analyst: no proposal. Pipeline: `NextStage` is null and proposal given |
| Running -> Failed | `Fail(reason, now)` | Running -> Failed, Agent | reason not blank |
| Running -> Escalated | `Escalate(kind, reason, now)` | Running -> Escalated, Agent, with kind | defined kind, reason not blank |
| Running -> Escalated | `RecordStage(...)` | same, kind derived (see table below) | outcome Blocked, loop cap or stage cap reached |
| Running -> Escalated | `AddUsage(usage, now)` / `RecordStage(...)` | same, `TokenBudget` | usage would exceed `TokenBudget`; usage/stage not recorded; call returns `TokenBudgetExceeded` |
| Running -> Queued | `Interrupt(now)` | Running -> Queued, Agent | `Attempt < Limits.MaxAttempts`; `StartedAt` cleared |
| Running -> Failed | `Interrupt(now)` | Running -> Failed, Agent | `Attempt >= Limits.MaxAttempts`; reason "The run was interrupted N times." |
| Queued -> Cancelled, Running -> Cancelled | `Cancel(by, now)` | -> Cancelled, `by` | status Queued or Running |

Illegal (all return `InvalidTransition`, no event): any method from a terminal state; `Start` from Running;
`Succeed`/`Fail`/`Escalate`/`Interrupt` from Queued.

## Escalation kinds

| Cause | Kind | Raised by |
|---|---|---|
| Runner lacks information to continue (any run kind) | `MissingContext` | `Escalate(MissingContext, ...)` |
| A pipeline stage returned `StageOutcome.Blocked` | `Blocked` | `RecordStage` |
| Reviewer bounced more than `MaxReviewCycles` | `ReviewLoopLimit` | `RecordStage` |
| Tester bounced more than `MaxTestCycles` | `TestLoopLimit` | `RecordStage` |
| `MaxStageExecutions` used up with stages still to run | `StageLimit` | `RecordStage` |
| A stage or usage would exceed `TokenBudget` | `TokenBudget` | `RecordStage`, `AddUsage` |

Downstream (D5): `MissingContext` -> `TaskItem.EscalateForMissingContext`; every other kind -> `TaskItem.FlagBlocked`.

## Interrupt and resume

```mermaid
sequenceDiagram
    participant Q as agent-runs queue
    participant W as Worker
    participant R as AgentRun
    Q->>W: RunAgentRun { AgentRunId, Attempt }
    W->>R: Start(now) [Attempt 1]
    W->>R: RecordStage(Planner) ... RecordStage(Architect)
    Note over W: worker crashes
    Q->>W: redelivery / startup sweep finds Running with no heartbeat
    W->>R: Interrupt(now) [Attempt < MaxAttempts -> Queued]
    W->>R: Start(now) [Attempt 2]
    Note over R: Stages kept, NextStage = Implementer
    W->>R: RecordStage(Implementer) ...
    W->>R: Succeed(proposal, now)
```

When `Attempt` has reached `MaxAttempts`, `Interrupt` fails the run instead and the message goes to the DLQ. Recorded
stages, token usage and loop counters survive an interrupt; only `Status` and `StartedAt` change.

## Cooperative cancel

`Cancel` on a Running run only flips the status; nothing stops the worker mid-call. The worker reloads the run (or checks
`Status`) between stages and before saving a result; when the status is no longer Running it stops. `RecordStage`,
`AddUsage`, `Succeed`, `Fail` and `Escalate` then fail with `NotRunning`/`InvalidTransition`, so a late result of a
cancelled run is discarded. No extra state exists (ADR 0013).
