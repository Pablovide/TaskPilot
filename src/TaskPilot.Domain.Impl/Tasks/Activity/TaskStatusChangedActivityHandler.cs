using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>TaskStatusChanged to ActivityType.StatusChanged, data <c>{"v":1,"from","to","score"?}</c> (ADR 0089).</summary>
public sealed class TaskStatusChangedActivityHandler(IActivityEntryRepository activity) : IDomainEventHandler<TaskStatusChanged>
{
    public Task<Result> HandleAsync(TaskStatusChanged domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, domainEvent.ChangedBy, ActivityType.StatusChanged,
            ActivityData.StatusChanged(domainEvent.From, domainEvent.To, domainEvent.Score?.Value),
            domainEvent.OccurredAt, cancellationToken);
    }
}
