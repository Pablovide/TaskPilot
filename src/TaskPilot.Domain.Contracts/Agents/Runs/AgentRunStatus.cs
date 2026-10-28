namespace TaskPilot.Domain.Agents.Runs;

public enum AgentRunStatus
{
    Queued = 0,
    Running = 1,
    Succeeded = 2,
    Failed = 3,
    Escalated = 4,
    Cancelled = 5,
}
