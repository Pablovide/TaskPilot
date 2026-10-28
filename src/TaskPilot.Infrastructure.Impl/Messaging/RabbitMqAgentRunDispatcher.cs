using System.Text.Json;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;

namespace TaskPilot.Infrastructure.Messaging;

internal sealed partial class RabbitMqAgentRunDispatcher(RabbitMqConnection connection, ILogger<RabbitMqAgentRunDispatcher> logger) : IAgentRunDispatcher
{
    public async Task DispatchAsync(AgentRunId agentRunId, int attempt, CancellationToken cancellationToken = default)
    {
        var channel = await connection.GetChannelAsync(cancellationToken);
        var body = JsonSerializer.SerializeToUtf8Bytes(new RunAgentRun(agentRunId, attempt));
        var properties = new BasicProperties { Persistent = true, ContentType = "application/json" };
        await channel.BasicPublishAsync(AgentMessaging.Exchange, AgentMessaging.RoutingKey, mandatory: true, properties, body, cancellationToken);
        LogPublished(agentRunId, attempt);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Published agent run {AgentRunId} attempt {Attempt}")]
    private partial void LogPublished(AgentRunId agentRunId, int attempt);
}
