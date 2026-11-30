using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Projects.Repositories.Sync;
using TaskPilot.Infrastructure.Git;
using TaskPilot.Infrastructure.Messaging;

namespace TaskPilot.Worker;

/// <summary>
/// The RabbitMQ adapter of the repository queue (3.5b G4, ADR 0104): prefetch 1, manual ack, on a channel of its own. What a
/// message means is <see cref="RepositorySyncHandler"/>'s business.
/// </summary>
public sealed partial class RepositorySyncConsumer(
    RabbitMqConnection connection,
    IServiceScopeFactory scopeFactory,
    GitSelfCheck selfCheck,
    ILogger<RepositorySyncConsumer> logger) : BackgroundService
{
    // DECISION (WS2, ADR 0107): an infrastructure failure is retried here, each time in a new scope, at most MaxAttempts times;
    // then the message is rejected to the dead-letter queue. Rejected: requeueing, which keeps no attempt count on a classic
    // queue and would redeliver a poison message for ever.
    private const int MaxAttempts = 3;

    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            selfCheck.Run();
        }
        catch (Exception exception)
        {
            // Already logged. The agent runs must keep working; each sync will fail and be dead-lettered.
            LogSelfCheckFailed(exception.GetType().Name);
        }

        // DECISION (review 2 R2-01, ADR 0107): one delivery is handled at a time in this process, across resubscriptions. Each new
        // channel has its own dispatcher, so without this gate a redelivery after a resubscribe ran beside the handler of the lost
        // channel. A delivery whose channel closed while it waited is skipped: the broker delivers it again on the new channel.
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
                    // DECISION (review 1 R1-12, ADR 0107): the consumer subscribes again on a new channel when its channel shuts
                    // down (the broker's consumer timeout, a protocol error, a lost connection) or the broker cancels it.
                    // Rejected: exiting so that the host restarts, which would also stop the agent run consumer of this process.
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
                    await channel.BasicConsumeAsync(RepositoryMessaging.Queue, autoAck: false, consumer, stoppingToken);
                    delay = TimeSpan.FromSeconds(1);
                    await lost.Task.WaitAsync(stoppingToken);

                    LogSubscriptionLost();
                    // Closing the channel also takes it out of the connection's automatic recovery: there is never a second
                    // consumer of this queue in this process.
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
                if (!((AsyncEventingBasicConsumer)sender).Channel.IsOpen) return;
                await ProcessDeliveryAsync(sender, delivery);
            }
            finally
            {
                deliveryGate.Release();
            }
        }

        async Task ProcessDeliveryAsync(object sender, BasicDeliverEventArgs delivery)
        {
            var deliveryChannel = ((AsyncEventingBasicConsumer)sender).Channel;
            var type = delivery.BasicProperties.Type;
            SyncRepository? sync = null;
            DeleteRepositoryClone? delete = null;
            try
            {
                if (type == RepositoryMessaging.SyncRepositoryType)
                {
                    sync = JsonSerializer.Deserialize<SyncRepository>(delivery.Body.Span);
                    EnsureIds(sync?.ProjectId, sync?.LinkId);
                }
                else if (type == RepositoryMessaging.DeleteRepositoryCloneType)
                {
                    delete = JsonSerializer.Deserialize<DeleteRepositoryClone>(delivery.Body.Span);
                    EnsureIds(delete?.ProjectId, delete?.LinkId);
                }
                else
                {
                    throw new NotSupportedException("Unknown repository message type.");
                }
            }
            catch (Exception exception) when (exception is JsonException or NotSupportedException)
            {
                LogPoisonMessage(exception, delivery.DeliveryTag);
                await deliveryChannel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, stoppingToken);
                return;
            }

            var projectId = sync?.ProjectId ?? delete!.ProjectId;
            var linkId = sync?.LinkId ?? delete!.LinkId;
            RepositorySyncHandling? handled = null;
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var handler = scope.ServiceProvider.GetRequiredService<RepositorySyncHandler>();
                    handled = sync is not null
                        ? await handler.HandleAsync(sync, Now, stoppingToken)
                        : await handler.HandleAsync(delete!, stoppingToken);
                    break;
                }
                // Shutting down: the message stays unacknowledged and the broker delivers it again.
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
                catch (Exception exception)
                {
                    // Only the type: the text of an exception from the clone may repeat what the remote sent (G4).
                    LogAttemptFailed(exception.GetType().Name, attempt, projectId, linkId);
                }

                if (attempt == MaxAttempts) break;
                try { await Task.Delay(RetryDelay * attempt, stoppingToken); }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            }

            // Acknowledged outside the retry: an ack that fails must not run the sync again.
            if (handled is { } handling)
            {
                LogHandled(type!, handling, projectId, linkId);
                await deliveryChannel.BasicAckAsync(delivery.DeliveryTag, multiple: false, stoppingToken);
                return;
            }

            if (sync is not null)
            {
                await RecordAbandonedAsync(sync, stoppingToken);
            }

            LogDeadLettered(type!, projectId, linkId);
            await deliveryChannel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, stoppingToken);
        }
    }

    // A channel the broker or a lost connection already closed may fail to close again; that must not end the consumer.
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

    // Best effort: when the database is what failed, the link stays Syncing and the dead-letter queue is the record; Sync
    // queues it again once the state is stale (ADR 0103).
    private async Task RecordAbandonedAsync(SyncRepository message, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<RepositorySyncHandler>().AbandonAsync(message, Now, cancellationToken);
        }
        catch (Exception exception)
        {
            LogAbandonFailed(exception.GetType().Name, message.ProjectId, message.LinkId);
        }
    }

    private static DateTimeOffset Now() => DateTimeOffset.UtcNow;

    private static void EnsureIds(ProjectId? projectId, RepositoryLinkId? linkId)
    {
        if (projectId is not { } project || project.Value == Guid.Empty || linkId is not { } link || link.Value == Guid.Empty)
        {
            throw new JsonException("Message fields are invalid.");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Worker broker connection failed; retrying in {Delay}")]
    private partial void LogBrokerRetry(Exception exception, TimeSpan delay);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The repository queue subscription was lost; subscribing again")]
    private partial void LogSubscriptionLost();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not close a repository consumer channel ({ExceptionType})")]
    private partial void LogChannelDisposeFailed(string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejecting poison repository message {DeliveryTag}")]
    private partial void LogPoisonMessage(Exception exception, ulong deliveryTag);

    [LoggerMessage(Level = LogLevel.Information, Message = "Handled {MessageType}: {Handling}, project {ProjectId} link {LinkId}")]
    private partial void LogHandled(string messageType, RepositorySyncHandling handling, ProjectId projectId, RepositoryLinkId linkId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Repository message failed ({ExceptionType}), attempt {Attempt}, project {ProjectId} link {LinkId}")]
    private partial void LogAttemptFailed(string exceptionType, int attempt, ProjectId projectId, RepositoryLinkId linkId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Dead-lettering {MessageType}, project {ProjectId} link {LinkId}")]
    private partial void LogDeadLettered(string messageType, ProjectId projectId, RepositoryLinkId linkId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not record the failed sync ({ExceptionType}), project {ProjectId} link {LinkId}")]
    private partial void LogAbandonFailed(string exceptionType, ProjectId projectId, RepositoryLinkId linkId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Git self-check failed ({ExceptionType})")]
    private partial void LogSelfCheckFailed(string exceptionType);
}
