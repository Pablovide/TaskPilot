namespace TaskPilot.Domain.Agents.Runs;

/// <summary>Why a run was queued (ADR 0138).</summary>
public enum AgentRunTrigger
{
    Normal = 0,
    Retry = 1,
}
