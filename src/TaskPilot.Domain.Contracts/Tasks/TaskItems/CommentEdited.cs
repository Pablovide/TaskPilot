using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.TaskItems;

public sealed record CommentEdited(
    TaskItemId TaskItemId,
    CommentId CommentId,
    Actor Editor,
    DateTimeOffset OccurredAt) : IDomainEvent;
