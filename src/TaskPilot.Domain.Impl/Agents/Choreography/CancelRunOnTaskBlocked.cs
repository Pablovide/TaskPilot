using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Choreography;

/// <summary>
/// task-status.md row 6 (P5, C16): a HUMAN flags the task blocked while a Pipeline run is active ->
/// <c>AgentRun.RequestCancellation(human)</c> (Queued: Cancelled at once; Running: the 3.6 watcher finishes it). A block set by the
/// agent (row 5) is the run's own escalation and is ignored; analyst runs are never cancelled here.
/// </summary>
public sealed class CancelRunOnTaskBlocked(IAgentRunRepository runs, IAgentRunLog log) : IDomainEventHandler<TaskBlocked>
{
    public async Task<Result> HandleAsync(TaskBlocked domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (domainEvent.BlockedBy.UserId is not { } human || !domainEvent.BlockedBy.IsHuman)
        {
            return Result.Success();
        }

        var active = await runs.GetActiveByTaskAsync(domainEvent.TaskItemId, cancellationToken);
        foreach (var run in active.Where(r => r.Kind == AgentRunKind.Pipeline))
        {
            var requested = run.RequestCancellation(human, domainEvent.OccurredAt);
            if (requested.IsFailure)
            {
                log.Warning(ChoreographyEvents.CancelRunNotApplied, run.Id, requested.Error.Code);
                continue;
            }

            await runs.UpdateAsync(run, cancellationToken);
        }

        return Result.Success();
    }
}
