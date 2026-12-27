using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Infrastructure.Messaging;

namespace TaskPilot.Worker;

/// <summary>
/// The RabbitMQ adapter of the delivery queue (ADR 0168), built like <see cref="RepositorySyncConsumer"/>: prefetch 1, manual ack, on a
/// channel of its own, one delivery at a time across resubscriptions. What a message means is <see cref="AgentDeliveryService"/>'s
/// business.
/// </summary>
public sealed partial class AgentDeliveryConsumer(
    RabbitMqConnection connection,
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ILogger<AgentDeliveryConsumer> logger) : BackgroundService
{
    // DECISION (ADR 0168): the retry shape of ADR 0107. When an attempt that had started throws, the second pass finds it started and
    // replaces it with the next one, so the domain's limit of three attempts counts exceptions too. Three passes are only used up when
    // nothing can be saved (the database is down): the message is dead-lettered and the sweep recovers the delivery later.
    private const int MaxPasses = 3;

    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // One delivery at a time in this process, across resubscriptions (ADR 0107, review 2 R2-01). It also covers RabbitMQ's consumer
        // timeout: the message that comes back waits here until the attempt it belongs to has ended, and is then an old one.
        using var deliveryGate = new SemaphoreSlim(1, 1);
        IChannel? channel = null;
        var delay = TimeSpan.FromSeconds(1);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    channel = await connection.CreateConsumerChannelAsync(stoppingToken);
                    var lost = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    Task SubscriptionLost()
                    {
                        lost.TrySetResult();
                        return Task.CompletedTask;
                    }

                    channel.ChannelShutdownAsync += (_, _) => SubscriptionLost();
                    await channel.BasicQosAsync(0, 1, global: false, stoppingToken);
                    var consumer = new AsyncEventingBasicConsumer(channel);
                    consumer.ReceivedAsync += HandleDeliveryAsync;
                    consumer.UnregisteredAsync += (_, _) => SubscriptionLost();
                    await channel.BasicConsumeAsync(AgentDeliveryMessaging.Queue, autoAck: false, consumer, stoppingToken);
                    delay = TimeSpan.FromSeconds(1);
                    await lost.Task.WaitAsync(stoppingToken);

                    LogSubscriptionLost();
                    await DisposeQuietlyAsync(channel);
                    channel = null;
                    await Task.Delay(delay, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception exception)
                {
                    LogBrokerRetry(exception, delay);
                    if (channel is not null) await DisposeQuietlyAsync(channel);
                    channel = null;
                    try { await Task.Delay(delay, stoppingToken); }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                    delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, 30));
                }
            }
        }
        finally
        {
            if (channel is not null) await DisposeQuietlyAsync(channel);
        }

        async Task HandleDeliveryAsync(object sender, BasicDeliverEventArgs delivery)
        {
            await deliveryGate.WaitAsync(stoppingToken);
            try
            {
                var deliveryChannel = ((AsyncEventingBasicConsumer)sender).Channel;
                if (!deliveryChannel.IsOpen) return;
                await ProcessAsync(deliveryChannel, delivery, stoppingToken);
            }
            finally
            {
                deliveryGate.Release();
            }
        }
    }

    private async Task ProcessAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken stoppingToken)
    {
        DeliverAgentRun message;
        try
        {
            message = JsonSerializer.Deserialize<DeliverAgentRun>(delivery.Body.Span) ?? throw new JsonException("Message payload was null.");
            if (message.DeliveryId.Value == Guid.Empty || message.Attempt < 1) throw new JsonException("Message fields are invalid.");
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            LogPoisonMessage(exception, delivery.DeliveryTag);
            await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, stoppingToken);
            return;
        }

        AgentDeliveryHandling? handled = null;
        for (var pass = 1; ; pass++)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                handled = await scope.ServiceProvider.GetRequiredService<AgentDeliveryService>()
                    .DeliverAsync(message, clock.GetUtcNow, stoppingToken);
                break;
            }
            // Shutting down: the message stays unacknowledged and the broker delivers it again; the delivery stays open.
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception exception)
            {
                // Only the type: the text of an exception from Git or HTTP may repeat what the remote sent.
                LogPassFailed(exception.GetType().Name, pass, message.DeliveryId, message.Attempt);
            }

            if (pass == MaxPasses) break;
            try { await Task.Delay(RetryDelay * pass, clock, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
        }

        // Acknowledged outside the retry: an ack that fails must not run the delivery again.
        if (handled is { } handling and not AgentDeliveryHandling.Unknown)
        {
            LogHandled(message.DeliveryId, message.Attempt, handling);
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, stoppingToken);
            return;
        }

        LogDeadLettered(message.DeliveryId, message.Attempt);
        await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, stoppingToken);
    }

    private async Task DisposeQuietlyAsync(IChannel channel)
    {
        try
        {
            await channel.DisposeAsync();
        }
        catch (Exception exception)
        {
            LogChannelDisposeFailed(exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Worker broker connection failed; retrying in {Delay}")]
    private partial void LogBrokerRetry(Exception exception, TimeSpan delay);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The delivery queue subscription was lost; subscribing again")]
    private partial void LogSubscriptionLost();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not close a delivery consumer channel ({ExceptionType})")]
    private partial void LogChannelDisposeFailed(string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejecting poison delivery message {DeliveryTag}")]
    private partial void LogPoisonMessage(Exception exception, ulong deliveryTag);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Delivery pass {Pass} failed ({ExceptionType}), delivery {DeliveryId} attempt {Attempt}")]
    private partial void LogPassFailed(string exceptionType, int pass, AgentDeliveryId deliveryId, int attempt);

    [LoggerMessage(Level = LogLevel.Information, Message = "Delivery {DeliveryId} attempt {Attempt}: {Handling}")]
    private partial void LogHandled(AgentDeliveryId deliveryId, int attempt, AgentDeliveryHandling handling);

    [LoggerMessage(Level = LogLevel.Error, Message = "Dead-lettering delivery {DeliveryId} attempt {Attempt}")]
    private partial void LogDeadLettered(AgentDeliveryId deliveryId, int attempt);
}
