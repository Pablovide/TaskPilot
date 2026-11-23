using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.TaskItems;

public sealed record TaskStatusChanged(
    TaskItemId TaskItemId,
    TaskStatus From,
    TaskStatus To,
    Actor ChangedBy,
    DateTimeOffset OccurredAt,
    Score? Score = null) : IDomainEvent;
