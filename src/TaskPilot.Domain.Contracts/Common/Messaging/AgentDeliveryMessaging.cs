namespace TaskPilot.Domain.Common.Messaging;

/// <summary>Names of the delivery queue (ADR 0164). It hangs from the same exchanges as the agent runs.</summary>
public static class AgentDeliveryMessaging
{
    public const string Exchange = AgentMessaging.Exchange;
    public const string Queue = "agent-deliveries";
    public const string DeadLetterQueue = "agent-deliveries.dlq";
    public const string RoutingKey = "agent-deliveries";
}
