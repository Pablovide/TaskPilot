using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>AttachmentAdded to ActivityType.AttachmentAdded, data <c>{"v":1,"attachmentId","fileName","sizeBytes"}</c>; no content, no storage key (ADR 0089).</summary>
public sealed class AttachmentAddedActivityHandler(IActivityEntryRepository activity) : IDomainEventHandler<AttachmentAdded>
{
    public Task<Result> HandleAsync(AttachmentAdded domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, domainEvent.By, ActivityType.AttachmentAdded,
            ActivityData.AttachmentAdded(domainEvent.AttachmentId, domainEvent.FileName, domainEvent.SizeBytes),
            domainEvent.OccurredAt, cancellationToken);
    }
}
