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

## Trigger, retry and terminal reasons (post-3.8, ADRs 0138, 0140, 0141)

`Trigger` is `Normal` or `Retry`. `RetryOf` names the retried run: always set on a pipeline retry, never on a normal run,
optional on an analyst retry. A retry is a new run starting from its first stage; terminal states stay final.

A Failed or Escalated run has a fixed `FailureReason`. A Cancelled run may carry one when an agent flow ended it (for example
"Task left Backlog."). `FailureDetail` (sanitized, at most 500 characters) adds what the run panel shows: for invalid output,
the first line of the last violation (`Edit #i (path): rule`) or "The output did not match the schema".

A model call that passes its timeout is not retried: "The AI provider did not answer in time." (`ProviderTimeout`). A pipeline
run is Escalated `Blocked`; an analyst run is Failed.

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

## Minimal pipeline profile (task 3.8, ADRs 0123, 0129)

`RunLimits.Profile` Minimal (the default). The run stays Running while stages are recorded; the
stage recorder commits each one in a side scope (ADR 0131), so the transitions below are visible as they happen.

```mermaid
stateDiagram-v2
    state Running {
        [*] --> Planner: Start (base recorded first)
        Planner --> Implementer: Pass
        Implementer --> Reviewer: Pass
        Reviewer --> Implementer: Bounce (ReviewCycles < 3, ReviewCycles++)
        Reviewer --> Done: Pass (NextStage null)
    }
    Running --> Succeeded: Succeed(proposal) after Done
    Running --> Escalated: Planner/Implementer MissingContext
    Running --> Escalated: any stage Blocked
    Running --> Escalated: 4th Reviewer Bounce (ReviewLoopLimit)
    Running --> Escalated: stage cap / token budget
    Running --> Failed: start check, provider, timeout
    Running --> Cancelled: cancellation request
    Running --> Queued: Interrupt (resume at NextStage)
```

| Stage recorded | Outcome | `NextStage` after | Run | Escalation kind / reason |
|---|---|---|---|---|
| Planner | Pass | Implementer | Running | - |
| Planner | MissingContext | - | Escalated | `MissingContext` / "The agent needs more context from a human." |
| Implementer | Pass | Reviewer | Running | - |
| Implementer | MissingContext | - | Escalated | `MissingContext` / same fixed reason |
| Reviewer | Pass | null | Running, then `Succeed(proposal)` | - |
| Reviewer | Bounce, `ReviewCycles < 3` | Implementer (whatever the findings) | Running, `ReviewCycles + 1` | - |
| Reviewer | Bounce, `ReviewCycles == 3` | - | Escalated (9 stages: P, I, R x4) | `ReviewLoopLimit` / "The reviewer bounced more than 3 times." |
| any | Blocked | - | Escalated | `Blocked` / "The {stage} stage was blocked." |
| any | Pass/Bounce with `MaxStageExecutions` (20) used | - | Escalated | `StageLimit` |
| Reviewer | MissingContext | refused (`Agents.StageCannotAskForContext`) | unchanged | - |
| Architect / Tester | any | refused (`Agents.WrongStage`) | unchanged | - |

Recording a stage never counts its usage again (`countUsage: false`, C5); an invalid-output, budget or provider ending of a stage
call records no stage (the helper escalates or fails the run directly).

## Full pipeline profile (task 9b, ADR 0162)

`RunLimits.Profile` Full, chosen with `Agents__Pipeline__Profile=Full` when the run is queued. The run keeps its profile whatever the
configuration says later.

```mermaid
stateDiagram-v2
    state Running {
        [*] --> Planner: Start (base recorded first)
        Planner --> Architect: Pass
        Architect --> Implementer: Pass
        Implementer --> Reviewer: Pass
        Reviewer --> Architect: Bounce with Design or Pattern (ReviewCycles++)
        Reviewer --> Implementer: Bounce with Other or no finding (ReviewCycles++)
        Reviewer --> Tester: Pass
        Tester --> Implementer: Bounce (TestCycles++)
        Tester --> Done: Pass (NextStage null)
    }
    Running --> Succeeded: Succeed(proposal) after Done
    Running --> Escalated: Planner/Implementer MissingContext
    Running --> Escalated: any stage Blocked
    Running --> Escalated: 4th Reviewer Bounce (ReviewLoopLimit)
    Running --> Escalated: 4th Tester Bounce (TestLoopLimit)
    Running --> Escalated: stage cap / token budget
    Running --> Failed: start check, provider, timeout
    Running --> Cancelled: cancellation request
    Running --> Queued: Interrupt (resume at NextStage)
```

| Stage recorded | Outcome | `NextStage` after | Run | Escalation kind / reason |
|---|---|---|---|---|
| Planner | Pass | Architect | Running | - |
| Architect | Pass | Implementer | Running | - |
| Implementer | Pass | Reviewer | Running | - |
| Planner / Implementer | MissingContext | - | Escalated | `MissingContext` / "The agent needs more context from a human." |
| Reviewer | Pass | Tester | Running | - |
| Reviewer | Bounce, Design or Pattern among the findings, `ReviewCycles < 3` | Architect | Running, `ReviewCycles + 1` | - |
| Reviewer | Bounce, only Other or no finding, `ReviewCycles < 3` | Implementer | Running, `ReviewCycles + 1` | - |
| Reviewer | Bounce, `ReviewCycles == 3` | - | Escalated | `ReviewLoopLimit` / "The reviewer bounced more than 3 times." |
| Tester | Pass | null | Running, then `Succeed(proposal)` | - |
| Tester | Bounce, `TestCycles < 3` | Implementer, then Reviewer and Tester again | Running, `TestCycles + 1` | - |
| Tester | Bounce, `TestCycles == 3` | - | Escalated | `TestLoopLimit` / "The tester bounced more than 3 times." |
| any | Blocked | - | Escalated | `Blocked` / "The {stage} stage was blocked." |
| any | Pass/Bounce with `MaxStageExecutions` (20) used and a stage still to run | - | Escalated | `StageLimit` |
| Architect / Reviewer / Tester | MissingContext | refused (`Agents.StageCannotAskForContext`) | unchanged | - |
| Planner / Architect / Implementer | Bounce | refused (`Agents.StageCannotBounce`) | unchanged | - |

`ReviewCycles` counts the whole run; a tester bounce does not reset it. The stage cap can end a run before a fourth bounce does: three
Design bounces and three tester bounces use the 20 executions. `TestLoopLimit` follows the same task choreography as
`ReviewLoopLimit`: the agent flags the task blocked with the fixed reason, and `RetryAgentRun` clears that block.

The domain records any outcome a stage may have. The Worker's architect has no outcome field, so its valid answer is always a Pass.

## After Succeeded: the delivery

A run is final when it succeeds. In a project with agent push on, the same save creates its `AgentDelivery`, which has a state machine of its
own ([agent-delivery.md](agent-delivery.md)). Nothing that happens there changes the run or moves the task.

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
stages, token usage and loop counters survive an interrupt; only `Status` and `StartedAt` change. Because `Start` sets `StartedAt`
again, `StartedAt` and the `Duration` / `durationMs` derived from it cover the last attempt only (3.6 review 1 R1-09, documented
in `docs/domain/activity.md`, G6).

## Cooperative cancel (task 3.6, ADRs 0113 and 0116)

`CancelAgentRun` calls `RequestCancellation(by, now)`: a Queued run is Cancelled at once (actor = the human); a Running run keeps
its status and records `CancellationRequestedAt` / `CancellationRequestedBy`; a terminal run answers `Agents.RunNotActive`. The
executor's watcher reads the request between model calls and every 2 s during a call, cancels the call's token, discards the
handler's staged effects and calls `Cancel(Actor.Human(requestedBy), now)`. Usage committed before (one commit per provider attempt)
is kept. While the request is pending the run still counts as active (one active run per task). A stale Running run with a pending
request is cancelled by the sweeper or by `Interrupt`, never re-queued.

## Heartbeat and recovery (task 3.6)

`Start` sets `LastHeartbeatAt`; the executor calls `Heartbeat(now)` every `Agents__HeartbeatSeconds` in its own scope. The sweeper
(`messaging.md`, Sweep recovery) interrupts a Running run whose heartbeat is older than the timeout; a redelivered message for a
Running run with a fresh heartbeat is acknowledged without effect. When an overrunning call's actual usage passes the budget, the
usage is still added and the run is Escalated with `TokenBudget` (C3).
