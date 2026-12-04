using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Agents.Choreography;

/// <summary>
/// task-status.md row 1 (P5, C16): a Pipeline run starts -> <c>TaskItem.StartDoing(Agent)</c> (ToDo -> Doing) in the same unit of
/// work. A task already in Doing (a resume after an interruption, or a human moved it) is a silent no-op; any other business
/// failure (for example a block set meanwhile) is logged and recorded as a follow-up, never rolled back.
/// </summary>
public sealed class StartTaskOnRunStarted(ITaskItemRepository tasks, IAgentRunLog log, PipelineFollowUps followUps)
    : IDomainEventHandler<AgentRunStatusChanged>
{
    public async Task<Result> HandleAsync(AgentRunStatusChanged domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (!PipelineRunEvents.Is(domainEvent, AgentRunStatus.Running))
        {
            return Result.Success();
        }

        var task = await PipelineRunEvents.TaskAsync(tasks, domainEvent, cancellationToken);

        // DECISION: a task no longer assigned to the agent is not moved (the pipeline handler's start check fails the run, C23).
        if (task is null || task.Status != TaskStatus.ToDo || task.Assignee is not { IsAgent: true })
        {
            return Result.Success();
        }

        var started = task.StartDoing(Actor.Agent(), domainEvent.OccurredAt);
        if (PipelineRunEvents.AlreadyMoved(started))
        {
            return Result.Success();
        }

        if (started.IsFailure)
        {
            return PipelineRunEvents.NotApplied(log, followUps, domainEvent, ChoreographyEvents.StartTaskNotApplied, started.Error);
        }

        await tasks.UpdateAsync(task, cancellationToken);
        return Result.Success();
    }
}
