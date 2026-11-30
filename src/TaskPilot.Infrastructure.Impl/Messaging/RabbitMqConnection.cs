using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using TaskPilot.Domain.Common.Messaging;

namespace TaskPilot.Infrastructure.Messaging;

public sealed class RabbitMqConnection(IOptions<RabbitMqOptions> options) : IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private IConnection? connection;
    private IChannel? channel;

    public async Task<IChannel> GetChannelAsync(CancellationToken cancellationToken)
    {
        if (channel is { IsOpen: true }) return channel;
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (channel is { IsOpen: true }) return channel;
            var value = options.Value;
            var factory = new ConnectionFactory
            {
                HostName = value.Host,
                Port = value.Port,
                UserName = value.User,
                Password = value.Password,
                AutomaticRecoveryEnabled = true,
            };
            connection ??= await factory.CreateConnectionAsync(cancellationToken);
            channel = await connection.CreateChannelAsync(new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true), cancellationToken);
            await channel.ExchangeDeclareAsync(AgentMessaging.Exchange, ExchangeType.Direct, durable: true, cancellationToken: cancellationToken);
            await channel.ExchangeDeclareAsync(AgentMessaging.Exchange + ".dlx", ExchangeType.Direct, durable: true, cancellationToken: cancellationToken);
            await channel.QueueDeclareAsync(AgentMessaging.DeadLetterQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
            await channel.QueueBindAsync(AgentMessaging.DeadLetterQueue, AgentMessaging.Exchange + ".dlx", AgentMessaging.RoutingKey, cancellationToken: cancellationToken);
            await channel.QueueDeclareAsync(AgentMessaging.Queue, durable: true, exclusive: false, autoDelete: false,
                arguments: new Dictionary<string, object?> { ["x-dead-letter-exchange"] = AgentMessaging.Exchange + ".dlx", ["x-dead-letter-routing-key"] = AgentMessaging.RoutingKey }, cancellationToken: cancellationToken);
            await channel.QueueBindAsync(AgentMessaging.Queue, AgentMessaging.Exchange, AgentMessaging.RoutingKey, cancellationToken: cancellationToken);
            await channel.QueueDeclareAsync(RepositoryMessaging.DeadLetterQueue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
            await channel.QueueBindAsync(RepositoryMessaging.DeadLetterQueue, RepositoryMessaging.Exchange + ".dlx", RepositoryMessaging.RoutingKey, cancellationToken: cancellationToken);
            await channel.QueueDeclareAsync(RepositoryMessaging.Queue, durable: true, exclusive: false, autoDelete: false,
                arguments: new Dictionary<string, object?> { ["x-dead-letter-exchange"] = RepositoryMessaging.Exchange + ".dlx", ["x-dead-letter-routing-key"] = RepositoryMessaging.RoutingKey }, cancellationToken: cancellationToken);
            await channel.QueueBindAsync(RepositoryMessaging.Queue, RepositoryMessaging.Exchange, RepositoryMessaging.RoutingKey, cancellationToken: cancellationToken);
            return channel;
        }
        finally { gate.Release(); }
    }

    /// <summary>
    /// A channel of its own on the shared connection, for a consumer whose handler runs for minutes: deliveries of one channel
    /// are handled one after another, so on the shared channel a clone would hold back the agent runs. The caller disposes it.
    /// </summary>
    public async Task<IChannel> CreateConsumerChannelAsync(CancellationToken cancellationToken)
    {
        // Opens the connection and declares the topology first.
        await GetChannelAsync(cancellationToken);
        return await connection!.CreateChannelAsync(cancellationToken: cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (channel is not null) await channel.DisposeAsync();
        if (connection is not null) await connection.DisposeAsync();
        gate.Dispose();
    }
}
