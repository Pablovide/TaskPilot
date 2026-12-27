using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.TaskItems;

/// <summary>
/// A move into Backlog or ToDo removed the assignee (ADR 0158). Raised after the <see cref="TaskStatusChanged"/> of the same move.
/// It is not a reassignment: no note, no branch, nothing in the hand-over history.
/// </summary>
public sealed record TaskUnassigned(
    TaskItemId TaskItemId,
    Actor From,
    Actor By,
    UnassignReason Reason,
    DateTimeOffset OccurredAt) : IDomainEvent;
