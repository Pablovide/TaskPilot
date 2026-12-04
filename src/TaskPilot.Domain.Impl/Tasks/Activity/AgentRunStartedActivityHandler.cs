using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>
/// AgentRunStatusChanged into Running to ActivityType.AgentRunStarted (R6, C16), data <c>{"v":1,"kind":...,"attempt":n}</c>, actor
/// the agent. A restart after an interruption writes a second entry with the new attempt. Other transitions are ignored here.
/// </summary>
public sealed class AgentRunStartedActivityHandler(IActivityEntryRepository activity, IAgentRunRepository runs)
    : IDomainEventHandler<AgentRunStatusChanged>
{
    public async Task<Result> HandleAsync(AgentRunStatusChanged domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (domainEvent.To != AgentRunStatus.Running)
        {
            return Result.Success();
        }

        // The run is the one being saved (same unit of work), so the read hits the tracked instance with the new attempt.
        var run = await runs.GetByIdAsync(domainEvent.RunId, cancellationToken);
        if (run is null)
        {
            return Result.Success();
        }

        return await ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, domainEvent.Actor, ActivityType.AgentRunStarted,
            AgentRunActivityData.Started(domainEvent.Kind, run.Attempt), domainEvent.OccurredAt, cancellationToken);
    }
}
