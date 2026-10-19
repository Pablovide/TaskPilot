using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.TaskItems;

public sealed record TaskBlocked(
    TaskItemId TaskItemId,
    string Reason,
    Actor BlockedBy,
    DateTimeOffset OccurredAt) : IDomainEvent;
