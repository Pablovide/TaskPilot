using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.TaskItems;

public sealed record TaskCreated(
    TaskItemId TaskItemId,
    ProjectId ProjectId,
    TaskNumber Number,
    Actor Reporter,
    DateTimeOffset OccurredAt) : IDomainEvent;
