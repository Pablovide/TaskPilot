namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>What one delivery message led to. Every value but <see cref="Unknown"/> is acknowledged.</summary>
public enum AgentDeliveryHandling
{
    /// <summary>The attempt reached a final state (Delivered, Conflict, Failed, or Pushed with a failure code), and it is saved.</summary>
    Finished = 0,

    /// <summary>The attempt had been lost; the next one has its own message.</summary>
    Restarted = 1,

    /// <summary>An old message, or another worker owns the delivery now; nothing was written.</summary>
    Ignored = 2,

    /// <summary>No such delivery: the message is wrong and goes to the dead-letter queue.</summary>
    Unknown = 3,
}
