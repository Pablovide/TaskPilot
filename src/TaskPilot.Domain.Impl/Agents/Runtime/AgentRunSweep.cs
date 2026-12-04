using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>
/// The domain side of crash recovery (R5, C5, C9, ADR 0116), run by the Worker's <c>AgentRunSweeper</c> at startup and every
/// <see cref="AgentRunSweepOptions.Interval"/>:
/// <list type="bullet">
/// <item>Queued older than <c>QueuedOlderThan</c> (a publish lost after commit): re-published with the same attempt.</item>
/// <item>Running with a heartbeat older than <c>HeartbeatTimeout</c> (a dead Worker): <c>Interrupt</c> — cancelled when a human
/// asked (C5), back to Queued and re-published with the new attempt while attempts remain, else Failed "Worker interrupted too
/// many times.".</item>
/// </list>
/// Each run is handled in its own scope and unit of work, re-checked there, and published only after its commit. A second sweep
/// changes nothing a first one did not; a re-published notice for a run already started is a no-op for the consumer.
/// Safe with one Worker instance; several instances could publish the same notice twice (harmless) and are a documented limitation.
/// </summary>
public sealed class AgentRunSweep(
    IServiceScopeFactory scopes,
    IAgentRunRepository runs,
    AgentRunSweepOptions options)
{
    /// <summary>Most runs handled per sweep; the next sweep takes the rest (oldest first).</summary>
    public const int BatchSize = 100;

    public async Task<AgentRunSweepResult> SweepAsync(Func<DateTimeOffset> now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(now);

        var at = now();
        var queuedBefore = at - options.QueuedOlderThan;
        var heartbeatBefore = at - options.HeartbeatTimeout;
        var isStale = AgentRunStaleness.Predicate(queuedBefore, heartbeatBefore).Compile();
        var ids = (await runs.GetStaleAsync(queuedBefore, heartbeatBefore, BatchSize, cancellationToken))
            .Select(r => r.Id)
            .ToList();

        int republished = 0, requeued = 0, cancelled = 0, failed = 0, skipped = 0, errors = 0;
        foreach (var id in ids)
        {
            try
            {
                switch (await SweepOneAsync(id, isStale, now, cancellationToken))
                {
                    case SweepAction.Republished: republished++; break;
                    case SweepAction.Requeued: requeued++; break;
                    case SweepAction.Cancelled: cancelled++; break;
                    case SweepAction.Failed: failed++; break;
                    default: skipped++; break;
                }
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // One broken run (or a broker hiccup on its publish) must not stop the others; the next sweep retries it.
                errors++;
            }
        }

        return new AgentRunSweepResult(ids.Count, republished, requeued, cancelled, failed, skipped, errors);
    }

    private async Task<SweepAction> SweepOneAsync(
        AgentRunId id,
        Func<AgentRun, bool> isStale,
        Func<DateTimeOffset> now,
        CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IAgentRunRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IOptimisticUnitOfWork>();
        var dispatcher = scope.ServiceProvider.GetRequiredService<IAgentRunDispatcher>();

        var run = await repository.GetByIdAsync(id, cancellationToken);
        if (run is null || !isStale(run))
        {
            return SweepAction.Skipped;
        }

        if (run.Status == AgentRunStatus.Queued)
        {
            await dispatcher.DispatchAsync(run.Id, run.Attempt, cancellationToken);
            return SweepAction.Republished;
        }

        if (run.Interrupt(now()).IsFailure)
        {
            return SweepAction.Skipped;
        }

        await repository.UpdateAsync(run, cancellationToken);
        if ((await unitOfWork.SaveCheckedAsync(cancellationToken)).IsFailure)
        {
            // The executor wrote a heartbeat (or a human cancelled) meanwhile: the run is not stale any more.
            return SweepAction.Skipped;
        }

        switch (run.Status)
        {
            case AgentRunStatus.Queued:
                // Published after the commit (messaging.md), with the attempt the consumer will compare.
                await dispatcher.DispatchAsync(run.Id, run.Attempt, cancellationToken);
                return SweepAction.Requeued;
            case AgentRunStatus.Cancelled:
                return SweepAction.Cancelled;
            default:
                return SweepAction.Failed;
        }
    }

    private enum SweepAction
    {
        Skipped,
        Republished,
        Requeued,
        Cancelled,
        Failed,
    }
}
