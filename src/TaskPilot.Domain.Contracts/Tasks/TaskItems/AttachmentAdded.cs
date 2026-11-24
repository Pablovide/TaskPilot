using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.TaskItems;

public sealed record AttachmentAdded(
    TaskItemId TaskItemId,
    AttachmentId AttachmentId,
    string FileName,
    long SizeBytes,
    Actor By,
    DateTimeOffset OccurredAt) : IDomainEvent;
