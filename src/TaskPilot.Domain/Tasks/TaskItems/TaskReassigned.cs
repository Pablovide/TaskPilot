using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.TaskItems;

public sealed record TaskReassigned(
    TaskItemId TaskItemId,
    Actor From,
    Actor To,
    Actor By,
    DateTimeOffset OccurredAt) : IDomainEvent;
