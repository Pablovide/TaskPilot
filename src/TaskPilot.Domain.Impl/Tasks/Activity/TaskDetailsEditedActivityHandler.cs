using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>TaskDetailsEdited to ActivityType.DetailsEdited, data <c>{"v":1,"fields":["title","description"]}</c>: names, never values (ADR 0089).</summary>
public sealed class TaskDetailsEditedActivityHandler(IActivityEntryRepository activity) : IDomainEventHandler<TaskDetailsEdited>
{
    public Task<Result> HandleAsync(TaskDetailsEdited domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, domainEvent.By, ActivityType.DetailsEdited,
            ActivityData.DetailsEdited(domainEvent.TitleChanged, domainEvent.DescriptionChanged),
            domainEvent.OccurredAt, cancellationToken);
    }
}
