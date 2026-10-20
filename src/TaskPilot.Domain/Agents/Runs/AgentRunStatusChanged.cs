using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Runs;

/// <summary>Raised on every status change; the token usage is the run total so far; EscalationKind is set only when To is Escalated.</summary>
public sealed record AgentRunStatusChanged(
    AgentRunId RunId,
    TaskItemId TaskItemId,
    AgentRunKind Kind,
    AgentRunStatus From,
    AgentRunStatus To,
    Actor Actor,
    TokenUsage TokenUsage,
    DateTimeOffset OccurredAt,
    EscalationKind? EscalationKind = null) : IDomainEvent;
