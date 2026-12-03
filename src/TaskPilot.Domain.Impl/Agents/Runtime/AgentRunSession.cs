using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>
/// The writes of one execution on its run row while the handler runs (ADR 0116). Every one of them (heartbeat, each attempt's
/// usage) happens in a scope of its own on a fresh read of the row, so the executor's unit of work, which the handler shares and
/// where it may have staged work, is never saved mid-run (3.6 review 1 R1-04). The writes are serialized through one gate so two
/// of them never race each other on the row version. The executor's own saves (Start before, the terminal transition after)
/// always read the row again first, so no row version has to be carried over from these side writes.
/// </summary>
internal sealed class AgentRunSession(
    IServiceScopeFactory scopes,
    AgentRun run,
    Func<DateTimeOffset> now) : IDisposable
{
    /// <summary>How many times a usage commit re-reads the row after a conflict (a heartbeat of another process, a cancellation request).</summary>
    public const int UsageCommitAttempts = 3;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly int _attempt = run.Attempt;

    public AgentRun Run => run;

    /// <summary>
    /// Applies one attempt's template, usage and model to a fresh read of the row and saves only that row (C3, C8). A conflict (a
    /// human's cancellation request saved meanwhile) is retried on a new read; every retry runs in a new scope, so no domain event
    /// is dispatched twice. Throws <see cref="AgentRunLostException"/> when the row is no longer this execution's.
    /// </summary>
    public async Task CommitUsageAsync(RunUsageCommit commit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(commit);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                await using var scope = scopes.CreateAsyncScope();
                var runs = scope.ServiceProvider.GetRequiredService<IAgentRunRepository>();
                var sideUnitOfWork = scope.ServiceProvider.GetRequiredService<IOptimisticUnitOfWork>();
                var fresh = await runs.GetByIdAsync(run.Id, cancellationToken);
                if (fresh is null || fresh.Status != AgentRunStatus.Running || fresh.Attempt != _attempt)
                {
                    throw new AgentRunLostException();
                }

                _ = fresh.RecordPromptTemplate(commit.PromptTemplate);
                if (commit.Usage is not null)
                {
                    // An overrun escalates the row here exactly as it escalated the executor's run (C3).
                    _ = fresh.AddUsage(commit.Usage, commit.Model, commit.At);
                }

                await runs.UpdateAsync(fresh, cancellationToken);
                var saved = await sideUnitOfWork.SaveCheckedAsync(cancellationToken);
                if (saved.IsSuccess)
                {
                    return;
                }

                if (saved.Error.Code != ConcurrencyErrors.PreconditionFailed.Code || attempt == UsageCommitAttempts)
                {
                    throw new InvalidOperationException($"The run usage could not be saved ({saved.Error.Code}).");
                }
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Writes <c>LastHeartbeatAt</c> in a scope of its own; false when the run is no longer this execution's.</summary>
    public async Task<bool> HeartbeatAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var runs = scope.ServiceProvider.GetRequiredService<IAgentRunRepository>();
            var sideUnitOfWork = scope.ServiceProvider.GetRequiredService<IOptimisticUnitOfWork>();
            var fresh = await runs.GetByIdAsync(run.Id, cancellationToken);
            if (fresh is null || fresh.Status != AgentRunStatus.Running || fresh.Attempt != _attempt)
            {
                return false;
            }

            if (fresh.Heartbeat(now()).IsFailure)
            {
                return false;
            }

            await runs.UpdateAsync(fresh, cancellationToken);

            // A conflict (a cancellation request saved meanwhile) only skips this beat; the next one reads the row again.
            _ = await sideUnitOfWork.SaveCheckedAsync(cancellationToken);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>A fresh read of the row (separate scope), for the cancellation watcher.</summary>
    public async Task<AgentRunSnapshot?> ReadAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var runs = scope.ServiceProvider.GetRequiredService<IAgentRunRepository>();
        var fresh = await runs.GetByIdAsync(run.Id, cancellationToken);
        return fresh is null ? null : new AgentRunSnapshot(fresh.Status, fresh.Attempt, fresh.CancellationRequestedBy);
    }

    public void Dispose() => _gate.Dispose();
}
