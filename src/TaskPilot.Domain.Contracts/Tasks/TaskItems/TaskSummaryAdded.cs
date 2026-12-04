using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.TaskItems;

/// <summary>
/// Raised by <see cref="TaskItem.AddSummary"/> (C14, C15); the source of the <c>SummaryAdded</c> activity entry. <see cref="RunId"/>
/// is set for a run summary. DECISION: C14 names the time <c>At</c>; it is <c>OccurredAt</c> as on every domain event.
/// </summary>
public sealed record TaskSummaryAdded(
    TaskItemId TaskItemId,
    TaskSummaryId SummaryId,
    SummaryOutcome Outcome,
    Actor Author,
    AgentRunId? RunId,
    DateTimeOffset OccurredAt) : IDomainEvent;
