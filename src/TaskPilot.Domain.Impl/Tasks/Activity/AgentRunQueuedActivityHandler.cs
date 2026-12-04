using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>
/// AgentRunQueued to ActivityType.AgentRunQueued (R2, closes G1), data <c>{"v":1,"kind":...,"tokenBudget":...}</c>; the actor is
/// the human who asked for the run (QueueAnalystRun, or the answer that triggered the re-evaluation).
/// </summary>
public sealed class AgentRunQueuedActivityHandler(IActivityEntryRepository activity) : IDomainEventHandler<AgentRunQueued>
{
    public Task<Result> HandleAsync(AgentRunQueued domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, domainEvent.Actor, ActivityType.AgentRunQueued,
            AgentRunActivityData.Queued(domainEvent.Kind, domainEvent.TokenBudget), domainEvent.OccurredAt, cancellationToken);
    }
}
