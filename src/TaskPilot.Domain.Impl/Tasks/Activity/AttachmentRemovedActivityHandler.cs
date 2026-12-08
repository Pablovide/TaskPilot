using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>AttachmentRemoved activity includes only the attachment id and file name.</summary>
public sealed class AttachmentRemovedActivityHandler(IActivityEntryRepository activity) : IDomainEventHandler<AttachmentRemoved>
{
    public Task<Result> HandleAsync(AttachmentRemoved domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return ActivityEntryWriter.AddAsync(activity, domainEvent.TaskItemId, domainEvent.By, ActivityType.AttachmentRemoved,
            ActivityData.AttachmentRemoved(domainEvent.AttachmentId, domainEvent.FileName), domainEvent.OccurredAt, cancellationToken);
    }
}
