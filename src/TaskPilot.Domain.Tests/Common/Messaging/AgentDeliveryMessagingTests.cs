using System.Text.Json;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;

namespace TaskPilot.Domain.Tests.Common.Messaging;

public sealed class AgentDeliveryMessagingTests
{
    [Fact]
    public void TheQueueHangsFromTheAgentExchangeWithItsOwnDeadLetterQueue()
    {
        Assert.Equal(AgentMessaging.Exchange, AgentDeliveryMessaging.Exchange);
        Assert.Equal(
            ("agent-deliveries", "agent-deliveries.dlq", "agent-deliveries"),
            (AgentDeliveryMessaging.Queue, AgentDeliveryMessaging.DeadLetterQueue, AgentDeliveryMessaging.RoutingKey));
    }

    [Fact]
    public void TheMessageRoundTripsAndCarriesNoRepositoryData()
    {
        var message = new DeliverAgentRun(AgentDeliveryId.New(), 2);

        Assert.Equal(message, JsonSerializer.Deserialize<DeliverAgentRun>(JsonSerializer.SerializeToUtf8Bytes(message)));
        Assert.Equal(["DeliveryId", "Attempt"], typeof(DeliverAgentRun).GetProperties().Select(p => p.Name));
    }
}
