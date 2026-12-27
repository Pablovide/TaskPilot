using TaskPilot.Domain.Common.Messaging;

namespace TaskPilot.Infrastructure.Messaging;

/// <summary>
/// Stands in until the delivery queue exists (git delivery WS3 replaces it with the RabbitMQ dispatcher). Nothing creates a delivery
/// before that, so nothing calls it.
/// </summary>
// DECISION (ADR 0164): it throws instead of dropping the message silently; PostCommitMessages logs it as not published.
internal sealed class UnavailableAgentDeliveryDispatcher : IAgentDeliveryDispatcher
{
    public Task DispatchAsync(DeliverAgentRun message, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("The delivery queue is not available yet.");
}
