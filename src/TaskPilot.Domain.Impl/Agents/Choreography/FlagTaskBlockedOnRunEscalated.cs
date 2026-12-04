using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Choreography;

/// <summary>
/// task-status.md row 5 (P5, C16): a Pipeline run escalates with any kind but MissingContext ->
/// <c>TaskItem.FlagBlocked(run reason, Agent)</c>; the assignee (the agent) is unchanged (report 9a). The reason is the run's fixed
/// text (C4), never model output. A task already blocked is a no-op; a closed task is logged as a follow-up.
/// </summary>
public sealed class FlagTaskBlockedOnRunEscalated(
    ITaskItemRepository tasks, IAgentRunRepository runs, IAgentRunLog log, PipelineFollowUps followUps)
    : IDomainEventHandler<AgentRunStatusChanged>
{
    public async Task<Result> HandleAsync(AgentRunStatusChanged domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (!PipelineRunEvents.Is(domainEvent, AgentRunStatus.Escalated)
            || domainEvent.EscalationKind == EscalationKind.MissingContext)
        {
            return Result.Success();
        }

        var task = await PipelineRunEvents.TaskAsync(tasks, domainEvent, cancellationToken);
        if (task is null || task.Blocked is not null)
        {
            return Result.Success();
        }

        var run = await runs.GetByIdAsync(domainEvent.RunId, cancellationToken);
        var reason = string.IsNullOrWhiteSpace(run?.FailureReason) ? AgentRunReasons.Unexpected : run.FailureReason;
        var flagged = task.FlagBlocked(reason, Actor.Agent(), domainEvent.OccurredAt);
        if (flagged.IsFailure && flagged.Error == TaskErrors.AlreadyBlocked)
        {
            return Result.Success();
        }

        if (flagged.IsFailure)
        {
            return PipelineRunEvents.NotApplied(log, followUps, domainEvent, ChoreographyEvents.FlagBlockedNotApplied, flagged.Error);
        }

        await tasks.UpdateAsync(task, cancellationToken);
        return Result.Success();
    }
}
