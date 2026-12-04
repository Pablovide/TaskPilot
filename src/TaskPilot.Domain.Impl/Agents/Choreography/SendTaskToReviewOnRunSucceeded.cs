using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Choreography;

/// <summary>
/// task-status.md row 2 (P5, C16): a Pipeline run succeeds -> <c>TaskItem.SendToReview(Agent)</c> (Doing -> Review). A task
/// already moved (not in Doing) is a silent no-op; a task blocked meanwhile keeps its status, the run stays Succeeded with its
/// proposal, and the AgentRunFinished entry carries <c>followUp = not-applied:Tasks.Blocked</c>.
/// </summary>
public sealed class SendTaskToReviewOnRunSucceeded(ITaskItemRepository tasks, IAgentRunLog log, PipelineFollowUps followUps)
    : IDomainEventHandler<AgentRunStatusChanged>
{
    public async Task<Result> HandleAsync(AgentRunStatusChanged domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (!PipelineRunEvents.Is(domainEvent, AgentRunStatus.Succeeded))
        {
            return Result.Success();
        }

        var task = await PipelineRunEvents.TaskAsync(tasks, domainEvent, cancellationToken);
        if (task is null)
        {
            return Result.Success();
        }

        var sent = task.SendToReview(Actor.Agent(), domainEvent.OccurredAt);
        if (PipelineRunEvents.AlreadyMoved(sent))
        {
            return Result.Success();
        }

        if (sent.IsFailure)
        {
            return PipelineRunEvents.NotApplied(log, followUps, domainEvent, ChoreographyEvents.SendToReviewNotApplied, sent.Error);
        }

        await tasks.UpdateAsync(task, cancellationToken);
        return Result.Success();
    }
}
