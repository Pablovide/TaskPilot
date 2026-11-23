using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>CommentEdited to ActivityType.CommentEdited, data <c>{"v":1,"commentId"}</c>; no body is stored (ADR 0089).</summary>
public sealed class CommentEditedActivityHandler(IActivityEntryRepository activity) : IDomainEventHandler<CommentEdited>
{
    public Task<Result> HandleAsync(CommentEdited domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        return ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, domainEvent.Editor, ActivityType.CommentEdited,
            ActivityData.CommentEdited(domainEvent.CommentId), domainEvent.OccurredAt, cancellationToken);
    }
}
