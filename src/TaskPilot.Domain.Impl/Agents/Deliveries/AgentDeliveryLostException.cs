namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// The commit id could not be saved because the delivery belongs to another attempt now. It travels through
/// <see cref="IRepositoryWriter.PushAsync"/> so that nothing is pushed.
/// </summary>
internal sealed class AgentDeliveryLostException : Exception
{
    public AgentDeliveryLostException()
        : base("The delivery is no longer owned by this attempt.")
    {
    }

    public AgentDeliveryLostException(string message)
        : base(message)
    {
    }

    public AgentDeliveryLostException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
