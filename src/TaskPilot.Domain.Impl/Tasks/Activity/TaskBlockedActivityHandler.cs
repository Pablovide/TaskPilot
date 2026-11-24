using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>TaskBlocked to ActivityType.Blocked, data <c>{"v":1}</c>. The block reason is free text and is NOT stored (ADR 0089).</summary>
public sealed class TaskBlockedActivityHandler(IActivityEntryRepository activity) : IDomainEventHandler<TaskBlocked>
{
    public Task<Result> HandleAsync(TaskBlocked domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, domainEvent.BlockedBy, ActivityType.Blocked,
            ActivityData.Empty(), domainEvent.OccurredAt, cancellationToken);
    }
}
