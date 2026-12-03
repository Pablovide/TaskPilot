namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>The broker action of a delivery, decided by the domain so the consumer stays a thin adapter (ADR 0116).</summary>
public enum AgentRunAckAction
{
    /// <summary>Acknowledge: the message is done with.</summary>
    Ack = 0,

    /// <summary>Reject without requeue: the broker routes the message to <c>agent-runs.dlq</c>.</summary>
    Reject = 1,

    /// <summary>Neither: the channel closes with the host and the broker delivers the message again.</summary>
    None = 2,
}
