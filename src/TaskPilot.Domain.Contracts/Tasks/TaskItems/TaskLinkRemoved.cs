using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.TaskItems;

public sealed record TaskLinkRemoved(
    TaskItemId TaskItemId,
    TaskLinkId LinkId,
    TaskItemId TargetTaskId,
    LinkType LinkType,
    Actor By,
    DateTimeOffset OccurredAt) : IDomainEvent;
