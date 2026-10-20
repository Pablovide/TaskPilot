namespace TaskPilot.Domain.Common.Messaging;

public static class AgentMessaging
{
    public const string Exchange = "taskpilot.agents";
    public const string Queue = "agent-runs";
    public const string DeadLetterQueue = "agent-runs.dlq";
    public const string RoutingKey = "agent-runs";
}
