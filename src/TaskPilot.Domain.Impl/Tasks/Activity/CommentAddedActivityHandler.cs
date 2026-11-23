using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>
/// CommentAdded to ActivityType.CommentAdded, data <c>{"v":1,"commentId","replyTo"?}</c>. The event carries no reply-to, so the
/// task is loaded (tracked, already in memory) to read it from the comment; the body is never copied (ADR 0089).
/// </summary>
public sealed class CommentAddedActivityHandler(IActivityEntryRepository activity, ITaskItemRepository tasks)
    : IDomainEventHandler<CommentAdded>
{
    public async Task<Result> HandleAsync(CommentAdded domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var task = await tasks.GetByIdAsync(domainEvent.TaskItemId, cancellationToken);
        var replyTo = task?.Comments.FirstOrDefault(c => c.Id == domainEvent.CommentId)?.ReplyTo;

        return await ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, domainEvent.Author, ActivityType.CommentAdded,
            ActivityData.CommentAdded(domainEvent.CommentId, replyTo), domainEvent.OccurredAt, cancellationToken);
    }
}
