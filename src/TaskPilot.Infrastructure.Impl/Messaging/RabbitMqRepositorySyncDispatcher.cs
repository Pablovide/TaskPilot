using System.Text.Json;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;

namespace TaskPilot.Infrastructure.Messaging;

internal sealed partial class RabbitMqRepositorySyncDispatcher(RabbitMqConnection connection, ILogger<RabbitMqRepositorySyncDispatcher> logger)
    : IRepositorySyncDispatcher
{
    public Task DispatchAsync(SyncRepository message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        return PublishAsync(message, RepositoryMessaging.SyncRepositoryType, message.ProjectId, message.LinkId, cancellationToken);
    }

    public Task DispatchAsync(DeleteRepositoryClone message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        return PublishAsync(message, RepositoryMessaging.DeleteRepositoryCloneType, message.ProjectId, message.LinkId, cancellationToken);
    }

    private async Task PublishAsync<TMessage>(
        TMessage message, string type, ProjectId projectId, RepositoryLinkId linkId, CancellationToken cancellationToken)
    {
        var channel = await connection.GetChannelAsync(cancellationToken);
        var body = JsonSerializer.SerializeToUtf8Bytes(message);
        var properties = new BasicProperties { Persistent = true, ContentType = "application/json", Type = type };
        await channel.BasicPublishAsync(RepositoryMessaging.Exchange, RepositoryMessaging.RoutingKey, mandatory: true, properties, body, cancellationToken);
        LogPublished(type, projectId, linkId);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Published {MessageType} for project {ProjectId} link {LinkId}")]
    private partial void LogPublished(string messageType, ProjectId projectId, RepositoryLinkId linkId);
}
