using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>
/// Runs one delivery of <see cref="RunAgentRun"/> (R2, C4, C8, ADR 0116), provider and Git neutral. Resolved in the consumer's
/// scope: its unit of work is the one the handler shares, and the heartbeat and the cancellation watcher use scopes of their own.
/// </summary>
/// <remarks>
/// <para>Delivery rules: a Queued run starts only when <c>run.Attempt == message.Attempt</c>; a Running run is recovered
/// (<see cref="AgentRunDeliveryDecision"/> InterruptThenStart) only when the message is the one that started it and its heartbeat is
/// stale, or when the consumer retries its own failed execution; anything else is acknowledged as a no-op. <c>Start</c> is committed
/// before any model call.</para>
/// <para>Outcomes: Succeeded commits the handler's staged effects with <c>Succeed</c> in one unit of work (R8); every other outcome
/// discards them and commits only the terminal transition. Host stop leaves the run Running (never Failed on shutdown).</para>
/// </remarks>
public sealed class AgentRunExecutor(
    IServiceScopeFactory scopes,
    IAgentRunRepository runs,
    ITaskItemRepository tasks,
    IAiProviderConfigRepository providers,
    IOptimisticUnitOfWork unitOfWork,
    ILlmClientFactory clients,
    IEnumerable<IAgentRunHandler> handlers,
    IPromptBuilder prompts,
    ITokenEstimator tokens,
    IAgentRunLog log,
    AgentRuntimeOptions options,
    AgentRunSweepOptions sweepOptions,
    TimeProvider clock)
{
    /// <summary>The run attempt this execution started (committed), or null; the consumer passes it back when it retries.</summary>
    public int? StartedAttempt { get; private set; }

    /// <param name="message">The delivered notice.</param>
    /// <param name="now">The run clock (the Worker passes its <c>TimeProvider</c>; the domain never reads the system clock).</param>
    /// <param name="ownedAttempt">On an in-process retry of a failed execution, the attempt that execution started: that Running
    /// run is recovered at once instead of waiting for its heartbeat to go stale.</param>
    /// <param name="stoppingToken">The host stop token.</param>
    public async Task<AgentRunExecutionResult> ExecuteAsync(
        RunAgentRun message,
        Func<DateTimeOffset> now,
        int? ownedAttempt,
        CancellationToken stoppingToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(now);

        var run = await runs.GetByIdAsync(message.AgentRunId, stoppingToken);
        if (run is null)
        {
            return AgentRunExecutionResult.UnknownRun;
        }

        var admission = await AdmitAsync(run, message, now, ownedAttempt, stoppingToken);
        if (admission is not null)
        {
            return admission.Value;
        }

        if (run.Start(now()).IsFailure)
        {
            return AgentRunExecutionResult.Ignored;
        }

        // R2: Start (Queued -> Running, Attempt + 1) is committed before any model call. A conflict means another delivery
        // started it first: this one is a duplicate.
        await runs.UpdateAsync(run, stoppingToken);
        if ((await unitOfWork.SaveCheckedAsync(stoppingToken)).IsFailure)
        {
            return AgentRunExecutionResult.Ignored;
        }

        StartedAttempt = run.Attempt;
        try
        {
            return await RunStartedAsync(run, now, stoppingToken);
        }
        catch (AgentRunLostException)
        {
            // The sweeper or another delivery owns the row now; it finishes the run.
            return AgentRunExecutionResult.Ignored;
        }
    }

    /// <summary>
    /// The dead-letter path (R2, C4): attempts are used up or the execution kept failing. A run still active ends Failed with the
    /// sanitized reason "The run failed unexpectedly." (Cancelled by the requester when a cancellation is pending). True when a
    /// transition was committed.
    /// </summary>
    public async Task<bool> FailDeadLetteredAsync(AgentRunId runId, Func<DateTimeOffset> now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(now);

        unitOfWork.DiscardChanges();
        var run = await runs.GetByIdAsync(runId, cancellationToken);
        if (run is null || !run.IsActive)
        {
            return false;
        }

        if (run.CancellationRequestedBy is { } requestedBy)
        {
            _ = run.Cancel(Actor.Human(requestedBy), now());
        }
        else
        {
            // DECISION: Fail is only valid while Running, so a Queued run is started first; the timeline then shows a start and
            // the failure. Rejected: Cancel (nobody cancelled it) or leaving it Queued (the sweeper would publish it for ever).
            if (run.Status == AgentRunStatus.Queued)
            {
                _ = run.Start(now());
            }

            _ = run.Fail(AgentRunReasons.Unexpected, now());
        }

        await runs.UpdateAsync(run, cancellationToken);
        return (await unitOfWork.SaveCheckedAsync(cancellationToken)).IsSuccess;
    }

    private async Task<AgentRunExecutionResult?> AdmitAsync(
        AgentRun run,
        RunAgentRun message,
        Func<DateTimeOffset> now,
        int? ownedAttempt,
        CancellationToken cancellationToken)
    {
        if (run.IsTerminal)
        {
            return AgentRunExecutionResult.Ignored;
        }

        var maxAttempts = run.Limits.MaxAttempts;
        if (run.Status == AgentRunStatus.Queued)
        {
            if (run.Attempt != message.Attempt)
            {
                return AgentRunExecutionResult.Ignored;
            }

            return AgentRunDeliveryDecision.Decide(run.Status, run.Attempt, maxAttempts) == AgentRunDeliveryAction.Start
                ? null
                : AgentRunExecutionResult.DeadLetter;
        }

        // Running: either a redelivery of the message that started it (crash before ack) or our own retry.
        var owned = ownedAttempt == run.Attempt;
        if (!owned && (run.Attempt != message.Attempt + 1 || !IsHeartbeatStale(run, now())))
        {
            // DECISION: a live heartbeat means another execution (or the one this host is shutting down) still owns the run;
            // the message is acked and the sweeper recovers the run if that execution dies (ADR 0116).
            return AgentRunExecutionResult.Ignored;
        }

        if (AgentRunDeliveryDecision.Decide(run.Status, run.Attempt, maxAttempts) != AgentRunDeliveryAction.InterruptThenStart)
        {
            return AgentRunExecutionResult.DeadLetter;
        }

        if (run.Interrupt(now()).IsFailure)
        {
            return AgentRunExecutionResult.Ignored;
        }

        if (run.Status == AgentRunStatus.Queued)
        {
            return null;
        }

        // Interrupt cancelled the run (pending request, C5) or failed it at the attempt limit.
        await runs.UpdateAsync(run, cancellationToken);
        return (await unitOfWork.SaveCheckedAsync(cancellationToken)).IsSuccess
            ? AgentRunExecutionResult.Finished
            : AgentRunExecutionResult.Ignored;
    }

    private bool IsHeartbeatStale(AgentRun run, DateTimeOffset at) =>
        (run.LastHeartbeatAt ?? run.StartedAt) is not { } beat || beat < at - sweepOptions.HeartbeatTimeout;

    private async Task<AgentRunExecutionResult> RunStartedAsync(
        AgentRun run,
        Func<DateTimeOffset> now,
        CancellationToken stoppingToken)
    {
        var provider = await providers.GetAsync(stoppingToken);
        if (provider is null)
        {
            return await FinishAsync(run, AgentRunOutcome.Failed(AgentRunReasons.NoProviderConfigured), null, now);
        }

        var handler = handlers.FirstOrDefault(h => h.Kind == run.Kind);
        if (handler is null)
        {
            // R2: until 3.8 registers its handler a Pipeline run fails at once. DECISION: a missing handler for any other kind
            // is a deployment bug and fails with the generic reason.
            var reason = run.Kind == AgentRunKind.Pipeline ? AgentRunReasons.PipelineNotAvailable : AgentRunReasons.Unexpected;
            return await FinishAsync(run, AgentRunOutcome.Failed(reason), null, now);
        }

        // DECISION: a run whose task is gone (it cannot be deleted today) fails with the generic reason.
        var task = await tasks.GetByIdAsync(run.TaskItemId, stoppingToken);
        if (task is null)
        {
            return await FinishAsync(run, AgentRunOutcome.Failed(AgentRunReasons.Unexpected), null, now);
        }

        using var session = new AgentRunSession(scopes, unitOfWork, run, now);
        using var watcher = new AgentRunCancellationWatcher(session, log, clock, options.CancellationPoll);
        using var timeout = new CancellationTokenSource(options.RunTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, timeout.Token, watcher.Token);
        using var loops = CancellationTokenSource.CreateLinkedTokenSource(linked.Token);

        var helper = new StructuredCallHelper(
            clients.Create(provider),
            prompts,
            tokens,
            log,
            options,
            clock,
            new StructuredCallHooks(now, session.CommitAsync, watcher.CheckAsync, (delay, token) => Task.Delay(delay, clock, token)));
        var context = new AgentRunContext(run, task, task.ProjectId, provider, helper, prompts, clock);

        var heartbeat = HeartbeatLoopAsync(session, loops.Token);
        var polling = watcher.PollAsync(loops.Token);
        AgentRunOutcome? outcome = null;
        try
        {
            outcome = await handler.ExecuteAsync(context, linked.Token);
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            // Mapped below: requested cancellation, host stop or timeout.
        }
        finally
        {
            await loops.CancelAsync();
            await Task.WhenAll(heartbeat, polling);
        }

        if (linked.IsCancellationRequested)
        {
            if (watcher.IsRequested)
            {
                outcome = AgentRunOutcome.Cancelled();
            }
            else if (stoppingToken.IsCancellationRequested)
            {
                // R2: never Failed on shutdown; redelivery or the sweeper recovers the Running run.
                return AgentRunExecutionResult.HostStopping;
            }
            else if (timeout.IsCancellationRequested)
            {
                outcome = AgentRunOutcome.Failed(AgentRunReasons.TimedOut);
            }
        }

        if (outcome is null)
        {
            throw new InvalidOperationException("The handler ended without an outcome.");
        }

        if (outcome.IsSuccess)
        {
            // DECISION: a request that arrived after the last poll still wins over a success (R5: partial results are discarded).
            var latest = await session.ReadAsync(CancellationToken.None);
            if (latest is { IsCancellationRequested: true })
            {
                outcome = AgentRunOutcome.Cancelled();
            }
        }

        if (outcome.IsSuccess && run.Status == AgentRunStatus.Running)
        {
            if (run.Succeed(null, now()).IsSuccess)
            {
                await runs.UpdateAsync(run, CancellationToken.None);
                await session.CommitAsync(CancellationToken.None);
                return AgentRunExecutionResult.Finished;
            }

            // DECISION: a success the run refuses (a Pipeline without its proposal before 3.8) is a handler bug.
            outcome = AgentRunOutcome.Failed(AgentRunReasons.Unexpected);
        }

        return await FinishAsync(run, outcome, watcher.RequestedBy, now);
    }

    // Non-success (and the early failures): the handler's staged effects are discarded (the tracked unit of work is cleared),
    // the run is read again and only its terminal transition is committed. Usage already committed stays (R5).
    private async Task<AgentRunExecutionResult> FinishAsync(
        AgentRun run,
        AgentRunOutcome outcome,
        UserId? requestedBy,
        Func<DateTimeOffset> now)
    {
        var attempt = run.Attempt;
        unitOfWork.DiscardChanges();
        var fresh = await runs.GetByIdAsync(run.Id, CancellationToken.None);
        if (fresh is null || fresh.Status != AgentRunStatus.Running || fresh.Attempt != attempt)
        {
            // Already terminal (an overrun escalated it inside the helper, C3) or owned by another execution.
            return fresh is { IsTerminal: true } ? AgentRunExecutionResult.Finished : AgentRunExecutionResult.Ignored;
        }

        var at = now();
        var applied = outcome.Kind switch
        {
            AgentRunOutcomeKind.Failed => fresh.Fail(outcome.Reason, at),
            AgentRunOutcomeKind.Escalated => fresh.Escalate(outcome.EscalationKind!.Value, outcome.Reason, at),
            AgentRunOutcomeKind.Cancelled => fresh.Cancel(CancelActor(requestedBy ?? fresh.CancellationRequestedBy), at),
            _ => throw new InvalidOperationException("A success is not finished through this path."),
        };
        if (applied.IsFailure)
        {
            throw new InvalidOperationException($"The run could not be finished ({applied.Error.Code}).");
        }

        await runs.UpdateAsync(fresh, CancellationToken.None);
        if ((await unitOfWork.SaveCheckedAsync(CancellationToken.None)).IsFailure)
        {
            // The row changed between the read and the save; the consumer's retry reads it again in a fresh scope.
            throw new InvalidOperationException("The run changed while it was being finished.");
        }

        return AgentRunExecutionResult.Finished;
    }

    // C5: the executor finishes a requested cancellation as the human who asked. DECISION: a handler that returns Cancelled
    // without a request (none does today) cancels as the agent.
    private static Actor CancelActor(UserId? requestedBy) => requestedBy is { } by ? Actor.Human(by) : Actor.Agent();

    private async Task HeartbeatLoopAsync(AgentRunSession session, CancellationToken stop)
    {
        try
        {
            while (true)
            {
                await Task.Delay(options.Heartbeat, clock, stop);
                try
                {
                    if (!await session.HeartbeatAsync(stop))
                    {
                        return;
                    }
                }
                catch (Exception exception) when (!stop.IsCancellationRequested)
                {
                    log.Warning("HeartbeatFailed", session.Run.Id, exception.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
        }
    }
}
