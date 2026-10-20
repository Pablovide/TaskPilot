namespace TaskPilot.Domain.Agents.Runs;

public static class AgentRunDeliveryDecision
{
    public static AgentRunDeliveryAction Decide(AgentRunStatus status, int attempt, int maxAttempts)
    {
        if (attempt < 0 || maxAttempts < 1)
        {
            // DECISION: Invalid delivery limits are treated as poison messages and dead-lettered.
            return AgentRunDeliveryAction.DeadLetter;
        }

        return status switch
        {
            AgentRunStatus.Queued => attempt < maxAttempts ? AgentRunDeliveryAction.Start : AgentRunDeliveryAction.DeadLetter,
            AgentRunStatus.Running => attempt < maxAttempts ? AgentRunDeliveryAction.InterruptThenStart : AgentRunDeliveryAction.DeadLetter,
            AgentRunStatus.Succeeded or AgentRunStatus.Failed or AgentRunStatus.Escalated or AgentRunStatus.Cancelled => AgentRunDeliveryAction.Ignore,
            _ => AgentRunDeliveryAction.DeadLetter,
        };
    }
}
