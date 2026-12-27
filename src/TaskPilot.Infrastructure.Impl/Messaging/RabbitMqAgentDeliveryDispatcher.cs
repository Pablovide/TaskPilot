using System.Text.Json;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;

namespace TaskPilot.Infrastructure.Messaging;

internal sealed partial class RabbitMqAgentDeliveryDispatcher(RabbitMqConnection connection, ILogger<RabbitMqAgentDeliveryDispatcher> logger)
    : IAgentDeliveryDispatcher
{
    public async Task DispatchAsync(DeliverAgentRun message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        var channel = await connection.GetChannelAsync(cancellationToken);
        var body = JsonSerializer.SerializeToUtf8Bytes(message);
        var properties = new BasicProperties { Persistent = true, ContentType = "application/json" };
        await channel.BasicPublishAsync(
            AgentDeliveryMessaging.Exchange, AgentDeliveryMessaging.RoutingKey, mandatory: true, properties, body, cancellationToken);
        LogPublished(message.DeliveryId, message.Attempt);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Published delivery {DeliveryId} attempt {Attempt}")]
    private partial void LogPublished(AgentDeliveryId deliveryId, int attempt);
}
