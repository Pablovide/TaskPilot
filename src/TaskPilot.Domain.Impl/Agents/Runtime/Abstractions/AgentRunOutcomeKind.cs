namespace TaskPilot.Domain.Agents.Runtime.Abstractions;

/// <summary>How a run ended, as decided by a handler or the structured-call helper.</summary>
public enum AgentRunOutcomeKind
{
    Succeeded = 0,
    Failed = 1,
    Escalated = 2,
    Cancelled = 3,
}
