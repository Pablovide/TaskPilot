namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>The ack policy of ADR 0116 as a pure function: business outcomes are acked, host stop leaves the message unacked.</summary>
public static class AgentRunAck
{
    public static AgentRunAckAction For(AgentRunExecutionResult result) => result switch
    {
        AgentRunExecutionResult.Finished or AgentRunExecutionResult.Ignored => AgentRunAckAction.Ack,
        AgentRunExecutionResult.DeadLetter or AgentRunExecutionResult.UnknownRun => AgentRunAckAction.Reject,
        AgentRunExecutionResult.HostStopping => AgentRunAckAction.None,
        _ => throw new ArgumentOutOfRangeException(nameof(result), result, "Unknown execution result."),
    };
}
