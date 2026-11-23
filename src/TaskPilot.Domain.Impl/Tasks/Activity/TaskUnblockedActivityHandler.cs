using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>TaskUnblocked to ActivityType.Unblocked, data <c>{"v":1}</c> (ADR 0089).</summary>
public sealed class TaskUnblockedActivityHandler(IActivityEntryRepository activity) : IDomainEventHandler<TaskUnblocked>
{
    public Task<Result> HandleAsync(TaskUnblocked domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, domainEvent.UnblockedBy, ActivityType.Unblocked,
            ActivityData.Empty(), domainEvent.OccurredAt, cancellationToken);
    }
}
