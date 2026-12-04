# ADR 0113 - Agent run lifecycle additions: queued event, heartbeat, cancellation request, overrun accounting

- Status: Accepted
- Date: 2026-12-03
- Implements: R2, R5, C3, C4, C5, C6 of task 3.6 (`docs/orchestration/analyst-agent/contract.md`)
- Relates to: [0012](0012-crash-recovery-attempt.md) (attempts), [0013](0013-cooperative-cancel.md) (cancellation),
  [0044](0044-run-cancellation-and-single-active-run.md) (single active run), [0115](0115-agent-runtime-abstractions.md)

## Context

Task 3.6 runs agent work in the Worker. Four gaps in `AgentRun` stood in the way: the timeline could not record "queued" (gap
G1), a crashed Worker left runs Running forever (messaging.md OPEN design), `CancelAgentRun` flipped a Running run to Cancelled
while the Worker was still spending tokens, and an overrunning call dropped its usage, so the run total was not truthful.

## Decision

- **Queued event.** `AgentRun.Queue(taskId, kind, budget, limits, Actor queuedBy, now)` raises `AgentRunQueued(RunId, TaskItemId,
  Kind, Actor, TokenBudget, OccurredAt)`. The actor is the human who asked (QueueAnalystRun or the re-evaluation after the last
  answer). No status-change event is raised by queuing.
- **Heartbeat.** `LastHeartbeatAt` is set by `Start` and by `Heartbeat(now)` (Running only, else `Agents.NotRunning`), and
  cleared when `Interrupt` re-queues the run. `IAgentRunRepository.GetStaleAsync(queuedBefore, heartbeatBefore, max)` returns
  Queued runs with `QueuedAt < queuedBefore` and Running runs with `coalesce(LastHeartbeatAt, StartedAt) < heartbeatBefore`,
  oldest first; the predicate lives in the domain (`AgentRunStaleness`) so the repository translates exactly what the tests
  check. Index `(Status, QueuedAt)` serves it. `Interrupt` keeps `QueuedAt` (it orders a task's runs); a re-queued run is
  therefore immediately "stale Queued" for the sweeper, which only re-publishes it, and the consumer's attempt check turns a
  duplicate message into a no-op.
- **Cancellation request.** `RequestCancellation(UserId by, now)`: Queued -> Cancelled at once (actor = that human); Running ->
  `CancellationRequestedAt` / `CancellationRequestedBy` are set and the run stays Running (a second request is an idempotent
  success that keeps the first); terminal -> `Agents.RunNotActive` (409, replaces `Agents.InvalidTransition` in the
  CancelAgentRun contract). The executor finishes with `Cancel(Actor.Human(requestedBy), now)`. While a request is pending the
  run is still active (`IsActive`), so the single-active-run rule holds. `Interrupt` on a run with a pending request cancels it
  on behalf of the requester instead of re-queuing it, so neither the sweeper nor a redelivery can resurrect it.
- **Overrun accounting (C3).** `AddUsage` and `RecordStage` always add the usage of a finished call; when it overruns the
  budget the run escalates with `TokenBudget` and the method still returns `Agents.TokenBudgetExceeded`. An overrunning stage is
  not recorded (its outcome is never applied). The pre-call check of the structured-call helper stays the main guard.
- **Model and template.** `AddUsage(usage, model, now)` records the last non-blank model (max 200); the old overload delegates
  with null. `RecordPromptTemplate(id)` (Running only, max 100) stores e.g. `analyst.v1`. Duration is `FinishedAt - StartedAt`,
  not stored.
- **Sanitized reasons (C4).** One constants class `AgentRunReasons`; `Interrupt` fails with "Worker interrupted too many times."
- **Race guard.** A filtered unique index on `TaskItemId` where `Status IN (0, 1)` (Queued, Running; enums are stored as tinyint).
  Its violation surfaces as `ConcurrencyErrors.PreconditionFailed` from the existing unit of work and is mapped to
  `Agents.RunAlreadyActive` by the application (C13).

## Consequences

- The lead adds the migration (new columns, FK `CancellationRequestedBy -> Users`, the two indexes) and regenerates
  `db/init/010-schema.sql`.
- Existing callers of `Queue` pass an actor; existing tests of the old "usage not added" behaviour now assert the C3 behaviour.
- Multi-instance Workers can double-sweep the same stale run; the attempt check keeps that harmless but it is documented as a
  limitation (single Worker in the MVP).

## Options considered (rejected)

- Resetting `QueuedAt` on re-queue: loses the original order of a task's runs and is not needed for idempotency.
- A separate `CancelRequested` status: changes the state machine for every reader; a timestamp keeps the status set intact.
- Dropping overrunning usage (old D3.b): the run would under-report tokens that were really spent.
