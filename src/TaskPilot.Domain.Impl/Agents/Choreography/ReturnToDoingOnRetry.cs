using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Agents.Choreography;

/// <summary>
/// C10 (ADR 0141): a Pipeline run queued by a retry starts on a task in Review -> <c>TaskItem.ReturnToDoing(Agent)</c>. ToDo is
/// <see cref="StartTaskOnRunStarted"/>'s row; Doing needs no move.
/// </summary>
public sealed class ReturnToDoingOnRetry(
    ITaskItemRepository tasks, IAgentRunRepository runs, IAgentRunLog log, PipelineFollowUps followUps)
    : IDomainEventHandler<AgentRunStatusChanged>
{
    public async Task<Result> HandleAsync(AgentRunStatusChanged domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (!PipelineRunEvents.Is(domainEvent, AgentRunStatus.Running))
        {
            return Result.Success();
        }

        var run = await runs.GetByIdAsync(domainEvent.RunId, cancellationToken);
        if (run is not { Trigger: AgentRunTrigger.Retry })
        {
            return Result.Success();
        }

        var task = await PipelineRunEvents.TaskAsync(tasks, domainEvent, cancellationToken);
        if (task is null || task.Status != TaskStatus.Review || task.Assignee is not { IsAgent: true })
        {
            return Result.Success();
        }

        var returned = task.ReturnToDoing(Actor.Agent(), domainEvent.OccurredAt);
        if (returned.IsFailure)
        {
            return PipelineRunEvents.NotApplied(
                log, followUps, domainEvent, ChoreographyEvents.ReturnToDoingNotApplied, returned.Error);
        }

        await tasks.UpdateAsync(task, cancellationToken);
        return Result.Success();
    }
}
