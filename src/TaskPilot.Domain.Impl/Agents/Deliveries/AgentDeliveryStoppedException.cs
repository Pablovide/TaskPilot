namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// The project changed while the push waited, and it must not be sent any more. It travels through
/// <see cref="IRepositoryWriter.PushAsync"/> as <see cref="AgentDeliveryLostException"/> does, so that nothing is pushed.
/// </summary>
internal sealed class AgentDeliveryStoppedException : Exception
{
    public AgentDeliveryStoppedException()
        : this(AgentDeliveryFailure.PushNotAllowed)
    {
    }

    public AgentDeliveryStoppedException(AgentDeliveryFailure failure)
        : base(AgentDeliveryFailures.MessageFor(failure))
    {
        Failure = failure;
    }

    public AgentDeliveryStoppedException(string message)
        : base(message)
    {
    }

    public AgentDeliveryStoppedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>The code the delivery ends with.</summary>
    public AgentDeliveryFailure Failure { get; } = AgentDeliveryFailure.PushNotAllowed;
}
