using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.TaskItems;

public sealed record TaskUnblocked(
    TaskItemId TaskItemId,
    Actor UnblockedBy,
    DateTimeOffset OccurredAt) : IDomainEvent;
