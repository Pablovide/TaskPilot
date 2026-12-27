namespace TaskPilot.Domain.Common.Messaging;

/// <summary>
/// Publishes the delivery messages. Call it only after the unit of work has committed, never inside it
/// (docs/architecture/messaging.md). A broker failure throws.
/// </summary>
public interface IAgentDeliveryDispatcher
{
    Task DispatchAsync(DeliverAgentRun message, CancellationToken cancellationToken = default);
}
