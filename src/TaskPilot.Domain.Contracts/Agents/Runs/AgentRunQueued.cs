using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Runs;

/// <summary>
/// Raised by <see cref="AgentRun.Queue"/> (R2, closes gap G1): the activity timeline records "queued" with the actor who asked
/// for the run (a human for QueueAnalystRun and for the re-evaluation after the last answer).
/// </summary>
public sealed record AgentRunQueued(
    AgentRunId RunId,
    TaskItemId TaskItemId,
    AgentRunKind Kind,
    Actor Actor,
    int TokenBudget,
    DateTimeOffset OccurredAt,
    AgentRunTrigger Trigger = AgentRunTrigger.Normal,
    AgentRunId? RetryOf = null) : IDomainEvent;
