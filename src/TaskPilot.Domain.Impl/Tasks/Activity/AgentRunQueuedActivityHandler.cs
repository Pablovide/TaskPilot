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

        // C8: a retry is its own entry type (for both kinds) instead of AgentRunQueued / AgentHandover.
        var retry = domainEvent.Trigger == AgentRunTrigger.Retry;
        return ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, domainEvent.Actor,
            retry ? ActivityType.AgentRunRetried : ActivityType.AgentRunQueued,
            retry
                ? AgentRunActivityData.Retried(domainEvent.RunId, domainEvent.Kind, domainEvent.RetryOf)
                : AgentRunActivityData.Queued(domainEvent.Kind, domainEvent.TokenBudget),
            domainEvent.OccurredAt, cancellationToken);
    }
}
