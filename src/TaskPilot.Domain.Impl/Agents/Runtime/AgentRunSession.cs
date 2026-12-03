using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>
/// The writes of one execution on its run row (ADR 0116). The run is tracked by the executor's unit of work, which the handler
/// shares; the heartbeat and the cancellation watcher read and write in scopes of their own so they never touch the handler's
/// tracked entities. Every aggregate has a rowversion, so a heartbeat written elsewhere would make the next save of the tracked
/// run fail; the session therefore serializes the run's writes through one gate and keeps the row's latest version, which the
/// tracked save uses as its expected version.
/// </summary>
internal sealed class AgentRunSession(
    IServiceScopeFactory scopes,
    IOptimisticUnitOfWork unitOfWork,
    AgentRun run,
    Func<DateTimeOffset> now) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly int _attempt = run.Attempt;
    private long _version = unitOfWork.GetLoadedVersion(run);

    public AgentRun Run => run;

    /// <summary>
    /// Commits the tracked unit of work (the run's usage, model and template; on success also the handler's effects) against the
    /// row's latest version. A conflict caused by a write this execution does not own (a human's cancellation request touches
    /// other columns) is refreshed and retried once, only when the save would not dispatch domain events twice.
    /// </summary>
    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var saved = await unitOfWork.SaveChangesAsync(run, _version, cancellationToken);
            if (saved.IsFailure && saved.Error.Code == ConcurrencyErrors.PreconditionFailed.Code && run.DomainEvents.Count == 0)
            {
                var fresh = await ReadCoreAsync(cancellationToken);
                if (fresh is null || fresh.Status != AgentRunStatus.Running || fresh.Attempt != _attempt)
                {
                    throw new AgentRunLostException();
                }

                _version = fresh.Version;
                saved = await unitOfWork.SaveChangesAsync(run, _version, cancellationToken);
            }

            if (saved.IsFailure)
            {
                // DECISION: a second conflict (or one with events pending) is not retried here: the dispatcher already ran, so
                // a retry would write the activity entries twice. The consumer's retry restarts in a fresh scope (ADR 0116).
                throw new InvalidOperationException($"The run could not be saved ({saved.Error.Code}).");
            }

            _version = unitOfWork.GetLoadedVersion(run);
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
            var saved = await sideUnitOfWork.SaveCheckedAsync(cancellationToken);
            if (saved.IsSuccess)
            {
                _version = sideUnitOfWork.GetLoadedVersion(fresh);
            }

            // A conflict (a cancellation request saved meanwhile) only skips this beat; the next one reads the row again.
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>A fresh read of the row (separate scope), for the cancellation watcher.</summary>
    public Task<AgentRunSnapshot?> ReadAsync(CancellationToken cancellationToken) => ReadCoreAsync(cancellationToken);

    public void Dispose() => _gate.Dispose();

    private async Task<AgentRunSnapshot?> ReadCoreAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var runs = scope.ServiceProvider.GetRequiredService<IAgentRunRepository>();
        var sideUnitOfWork = scope.ServiceProvider.GetRequiredService<IOptimisticUnitOfWork>();
        var fresh = await runs.GetByIdAsync(run.Id, cancellationToken);
        return fresh is null
            ? null
            : new AgentRunSnapshot(fresh.Status, fresh.Attempt, fresh.CancellationRequestedBy, sideUnitOfWork.GetLoadedVersion(fresh));
    }
}
