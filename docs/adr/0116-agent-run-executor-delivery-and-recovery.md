# ADR 0116 - Agent run executor: delivery and ack policy, heartbeat, cancellation watcher and sweeper

- Status: Accepted
- Date: 2026-12-03
- Implements: R2, R5, R6 (activity entries), C4, C5, C8, C9, C16 of task 3.6 (`docs/orchestration/analyst-agent/contract.md`)
- Relates to: [0012](0012-crash-recovery-attempt.md), [0013](0013-cooperative-cancel.md), [0044](0044-run-cancellation-and-single-active-run.md),
  [0086](0086-in-process-domain-event-dispatching.md), [0107](0107-repository-clone-store-and-sync-worker.md),
  [0113](0113-agent-run-lifecycle-additions.md), [0115](0115-agent-runtime-abstractions.md)

## Context

`AgentRunConsumer` acknowledged every `RunAgentRun` without doing anything. Task 3.6 runs agent work in the Worker: one generic,
provider- and Git-neutral executor for every run kind (Analyst now, Pipeline in 3.8), crash recovery for the OPEN design of
messaging.md, and human cancellation of a running run. Domain.Impl may reference only Domain.Contracts and the DI abstractions,
never reads the system clock (convention test) and logs only through the `IAgentRunLog` port.

## Decision

### Executor (`Domain.Impl/Agents/Runtime/AgentRunExecutor`)

Resolved in the consumer's DI scope, so its `IOptimisticUnitOfWork` is the one the handler shares. `ExecuteAsync(message, now,
ownedAttempt, stoppingToken)` returns an `AgentRunExecutionResult`; `AgentRunAck.For(result)` is the broker action:

| Result | When | Broker |
|---|---|---|
| `Finished` | a terminal transition was committed | ack |
| `Ignored` | terminal run; Queued run with `Attempt != message.Attempt`; Running run whose start was not this message's or whose heartbeat is fresh; a lost start race (`PreconditionFailed`) | ack |
| `HostStopping` | the host stop token fired during the handler | none (the channel closes, the broker redelivers) |
| `DeadLetter` | `AgentRunDeliveryDecision` says DeadLetter (attempts used up) | mark failed, reject without requeue |
| `UnknownRun` | no such run | reject without requeue |

1. **Admission.** A Queued run starts only when `run.Attempt == message.Attempt` (WS3 publishes attempt 0; the sweeper publishes
   the attempt of the re-queued run). A Running run is recovered (`Interrupt`, then `Start`) only when the message is the one that
   started it (`run.Attempt == message.Attempt + 1`) and its heartbeat (`LastHeartbeatAt ?? StartedAt`) is older than
   `AgentRunSweepOptions.HeartbeatTimeout`, or when the consumer retries its own failed execution (`ownedAttempt == run.Attempt`).
   A fresh heartbeat means a live execution owns the run: ack and no-op; the sweeper recovers it if that execution dies.
2. **Start.** `Start` (Queued -> Running, Attempt + 1) is committed with `SaveCheckedAsync` before anything else; a conflict means
   another delivery started it (Ignored).
3. **Preconditions.** No provider configuration -> `Fail("No AI provider is configured.")`. No handler for the kind -> Pipeline:
   `Fail("Pipeline arrives with task 3.8.")`, any other kind `Fail("The run failed unexpectedly.")`. Task missing -> the generic reason.
4. **Run.** The handler gets `AgentRunContext` with a `StructuredCallHelper` bound to the run and to `ILlmClientFactory.Create(provider)`.
   Its token links the host stop token, a `CancellationTokenSource(RunTimeout, TimeProvider)` and the cancellation watcher.
5. **Outcome.** Cancelled by the watcher -> `Cancel(Actor.Human(requestedBy))`; host stop -> `HostStopping`, the run stays
   Running (never Failed on shutdown); timeout -> `Fail("The run timed out.")`. A success is re-checked against a fresh read of the
   cancellation request (a request that arrived after the last poll wins, R5) and then committed as `Succeed` **together with the
   handler's staged effects** in the shared unit of work (R8). Every non-success outcome calls `DiscardChanges()` (the handler's
   effects are dropped), reads the run again and commits only the terminal transition; usage committed earlier stays. A run that
   is already terminal (an overrun escalated it inside the helper, C3) is left as it is.
6. **Exceptions.** Anything else propagates to the consumer (nack path below).

### Run writes, heartbeat and the rowversion

Every aggregate carries a rowversion. The heartbeat must not touch the handler's tracked entities, so it writes in a scope of its
own; that bumps the row's version and would make the next save of the tracked run fail. `AgentRunSession` therefore serializes
the run's writes through one gate and remembers the row's latest version: heartbeats update it after their own save, and every
save of the tracked run uses `IOptimisticUnitOfWork.SaveChangesAsync(run, latestVersion)`. A conflict from a write this execution
does not own (a human's cancellation request touches other columns) is refreshed and retried once, only when no domain event is
pending (a retry after dispatch would write activity entries twice); if the fresh row is no longer Running with this attempt the
execution stops without writing (`AgentRunLostException` -> Ignored). Any other conflict throws and the consumer's retry starts
over in a fresh scope.

Heartbeat: every `Agents__HeartbeatSeconds` (15 s) while the handler runs, `Heartbeat(now)` on a fresh read; it stops when the row
is no longer this execution's. A failed beat is logged (`HeartbeatFailed`, exception type only) and retried at the next tick.

### Cancellation watcher (R5, C5)

`AgentRunCancellationWatcher` reads the row afresh in its own scope before every model call (the helper's `BeforeCall` hook) and
every `Agents__CancellationPollSeconds` (2 s) during a call; on a request it cancels its token, which cancels the handler's linked
token. The run ends `Cancelled` by the requester; staged effects are discarded; usage already committed stays.

### Consumer (`Worker/AgentRunConsumer`)

Its own channel (a run takes minutes), prefetch 1, one delivery at a time across resubscriptions (same shape as ADR 0107). An
unexpected exception is retried in-process in a new scope up to `MaxDeliveryAttempts` (3) with 5 s x attempt backoff, passing the
attempt the failed execution started so the retry recovers its own run at once; each recovery uses one of the run's
`MaxAttempts`, so the two limits agree. When the retries are used up, or the result is `DeadLetter`, the consumer calls
`FailDeadLetteredAsync` (Running -> `Fail("The run failed unexpectedly.")`; Queued -> Start then Fail; a pending cancellation
request -> Cancelled by the requester) and rejects the message to `agent-runs.dlq`. A notice that carries `x-death` (it went
through the DLX before and was moved back by hand) is not run again: the run is marked failed and the notice rejected. Marking is
best effort: when the database is what failed, the run stays Running and the sweeper interrupts it once its heartbeat is stale,
so no run stays Running for ever.

### Sweeper (`Domain.Impl/Agents/Runtime/AgentRunSweep` + `Worker/AgentRunSweeper`)

At startup and every `Agents__Sweep__IntervalSeconds` (60 s): `GetStaleAsync(now - QueuedOlderThan, now - HeartbeatTimeout, 100)`.
Each run is re-read and re-checked (`AgentRunStaleness`) in its own scope and unit of work: Queued -> re-published with the same
attempt (no write); Running -> `Interrupt` (Cancelled when a cancellation is pending, C5; back to Queued and re-published with the
new attempt while attempts remain; else Failed "Worker interrupted too many times."). Publishing happens after the commit; a
conflicting save skips the run (it is alive again). One failing run is counted as an error and does not stop the others.

Idempotence: a second sweep changes no state; it may re-publish the same notice for a run still Queued, which the consumer's
attempt check turns into a no-op. Limitation: safe with one Worker instance; with several, two sweepers may publish the same
notice twice (harmless) and their `Interrupt` saves are serialized by the rowversion (the loser skips). A Queued run waiting behind
a long run is re-published every interval after `QueuedOlderThan`; the duplicates are acked as no-ops.

### Activity entries (R6, C16)

`AgentRunQueuedActivityHandler` (`AgentRunQueued`, actor = the human who queued, `{kind, tokenBudget}`),
`AgentRunStartedActivityHandler` (`AgentRunStatusChanged` into Running, `{kind, attempt}`) and `AgentRunFinishedActivityHandler`
(into a terminal status: `{kind, status, escalationKind?, reason?, tokens, durationMs, promptTemplate?}` plus the `TokenUsage`,
`Model` and `EstimatedCostUsd` columns; cost from `ILlmPricing` with the configured provider kind, always 0 for Ollama). Schema in
`docs/domain/activity.md`, with the G6 SQL query over `AgentRuns`.

### Clock and logging

The domain never reads the clock: the executor, the dead-letter path and the sweep take `Func<DateTimeOffset> now` (the Worker
passes `TimeProvider.GetUtcNow`), and timers and delays go through the injected `TimeProvider` (`Task.Delay(span, provider)`,
`CancellationTokenSource(span, provider)`), which tests replace with a manual clock. Logs go through `IAgentRunLog` (ADR 0118).

## Consequences

- No run stays Running for ever: host stop -> redelivery or sweeper; crash -> sweeper; repeated exceptions -> dead-letter path,
  else sweeper.
- A handler never saves and never changes the run status; effects of a non-success outcome are never committed.
- 3.8 registers `IAgentRunHandler` for Pipeline; until it also stages the proposal, a Pipeline success is refused by
  `Succeed` and ends with the generic reason (it must pass its proposal; the executor's success path is the place to extend).

## Options considered (rejected)

- Heartbeat in the handler's unit of work: it would commit staged effects early.
- Requeueing on exception (`BasicNack(requeue: true)`): a classic queue keeps no attempt count, so a poison run loops for ever.
- Marking the run Failed on host shutdown: a deployment would fail every running analysis; recovery is the sweeper's job.
- Ignoring the rowversion for heartbeats (no concurrency token on the run): the lead owns the conventions, and the token is what
  makes the sweeper and the executor safe against each other.

## Amendment - review 1 fixes (2026-12-03, R1-01, R1-02, R1-04, R1-07, R1-10, R1-12)

- **Success path (R1-01/R1-02).** Replaces "committed as `Succeed` together with the handler's staged effects in the shared unit
  of work". The executor calls `DiscardChanges()`, reads the run again tracked (terminal or another attempt: stop; a pending
  cancellation request: Cancelled), reads the task tracked, applies `outcome.Effects` (ADR 0115) and commits `Succeed(proposal)`
  with `SaveCheckedAsync`. On `PreconditionFailed` it repeats the discard, re-read and re-apply up to `SuccessCommitRetries` (3)
  more times with the validated output kept in memory; then it fails the run "The run failed unexpectedly." and logs the Warning
  `SuccessCommitConflict`. A conflict never re-executes the run and never calls the model again: a human comment, edit, block or
  move during the call costs one re-read. Events dispatched by a failed save are dropped with the tracked entities, so a
  re-application writes its activity entries once.
- **Run-row writes (R1-04).** `AgentRunSession` no longer saves the tracked run: the heartbeat and each attempt's usage
  (`CommitUsageAsync`: `RecordPromptTemplate`, then `AddUsage`, which escalates an overrun on the row exactly as on the
  execution's run) are written on a fresh read in a scope of their own, through one gate, retried on a conflict in a new scope
  (no event is dispatched twice). The executor's own saves (Start before; the terminal transition after) always read the row
  again, so no row version is carried between scopes and the "refresh once when no event is pending" rule is gone.
- **Template (R1-10).** `FinishAsync` and the success path re-apply the template id recorded on the execution's run to the fresh
  run, so an outcome reached before any usage commit (a budget escalation before the first call) still records `promptTemplate`.
- **Configuration (R1-07).** `AddAgentWorker` refuses `Agents__HeartbeatSeconds x 2 > Agents__Sweep__HeartbeatTimeoutSeconds`
  (`AgentRuntimeOptions.ValidateAgainst`): one late beat must not make the sweeper interrupt a healthy run.
- **Logging (R1-12).** The consumer's full-exception Debug line is written only when the host runs in Development.
- **Duplicate notices (R1-08).** Accepted as noise: a Queued run waiting behind a long run is re-published on every sweep after
  `QueuedOlderThan`; each duplicate is acked as a no-op (messaging.md).
