using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.TaskItems;

public sealed record AttachmentRemoved(
    TaskItemId TaskItemId,
    AttachmentId AttachmentId,
    string FileName,
    Actor By,
    DateTimeOffset OccurredAt) : IDomainEvent;
