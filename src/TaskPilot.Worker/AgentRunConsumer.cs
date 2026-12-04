using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Infrastructure.Messaging;

namespace TaskPilot.Worker;

/// <summary>
/// The RabbitMQ adapter of the agent-run queue (R2, ADR 0116): prefetch 1, manual ack, on a channel of its own (a run takes
/// minutes). What a delivery means is <see cref="AgentRunExecutor"/>'s business; the broker action is
/// <see cref="AgentRunAck.For"/>. An unexpected exception is retried in-process in a new scope at most
/// <see cref="MaxDeliveryAttempts"/> times; then the run is marked failed and the message dead-lettered.
/// </summary>
public sealed partial class AgentRunConsumer(
    RabbitMqConnection connection,
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    IHostEnvironment environment,
    ILogger<AgentRunConsumer> logger) : BackgroundService
{
    // DECISION (ADR 0116): the same retry shape as the repository consumer (ADR 0107): a classic queue keeps no attempt count,
    // so requeueing would redeliver a poison message for ever. Each retry recovers the run it started (Interrupt, then Start), so
    // the run's own MaxAttempts also bounds it.
    public const int MaxDeliveryAttempts = 3;

    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // One delivery at a time in this process, across resubscriptions (same reason as RepositorySyncConsumer, review 2 R2-01).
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
                    await channel.BasicConsumeAsync(AgentMessaging.Queue, autoAck: false, consumer, stoppingToken);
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
                if (!((AsyncEventingBasicConsumer)sender).Channel.IsOpen) return;
                await ProcessDeliveryAsync(((AsyncEventingBasicConsumer)sender).Channel, delivery, stoppingToken);
            }
            finally
            {
                deliveryGate.Release();
            }
        }
    }

    private async Task ProcessDeliveryAsync(IChannel channel, BasicDeliverEventArgs delivery, CancellationToken stoppingToken)
    {
        RunAgentRun message;
        try
        {
            message = JsonSerializer.Deserialize<RunAgentRun>(delivery.Body.Span)
                ?? throw new JsonException("Message payload was null.");
            if (message.AgentRunId.Value == Guid.Empty || message.Attempt < 0) throw new JsonException("Message fields are invalid.");
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            LogPoisonMessage(exception, delivery.DeliveryTag);
            await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, stoppingToken);
            return;
        }

        // DECISION (ADR 0116): a notice that already went through the dead-letter exchange (moved back by hand) is not run again:
        // the run is marked failed if still active and the notice goes back to the DLQ. Queue the run again through the API.
        if (WasDeadLettered(delivery))
        {
            await MarkDeadLetteredAsync(message.AgentRunId, stoppingToken);
            await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, stoppingToken);
            return;
        }

        AgentRunExecutionResult? result = null;
        int? ownedAttempt = null;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var executor = scope.ServiceProvider.GetRequiredService<AgentRunExecutor>();
                try
                {
                    result = await executor.ExecuteAsync(message, Now, ownedAttempt, stoppingToken);
                    break;
                }
                finally
                {
                    ownedAttempt = executor.StartedAttempt ?? ownedAttempt;
                }
            }
            // Shutting down: the message stays unacknowledged and the broker delivers it again; the run stays Running (R2).
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception exception)
            {
                // Only the type: the message of an exception may quote prompts, model output or the database.
                LogAttemptFailed(exception.GetType().Name, attempt, message.AgentRunId);
                // Lead (3.6 phase 5): the full exception only at Debug, for diagnosis on a developer machine. Review 1 R1-12: only
                // in Development (R6), like LoggerAgentRunLog.Detail: an EF message can quote SQL and parameter values.
                if (environment.IsDevelopment())
                {
                    LogAttemptFailedDetail(exception, message.AgentRunId);
                }
            }

            if (attempt == MaxDeliveryAttempts) break;
            try { await Task.Delay(RetryDelay * attempt, clock, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
        }

        var outcome = result ?? AgentRunExecutionResult.DeadLetter;
        LogHandled(message.AgentRunId, message.Attempt, outcome);
        switch (AgentRunAck.For(outcome))
        {
            case AgentRunAckAction.Ack:
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, stoppingToken);
                break;
            case AgentRunAckAction.Reject:
                if (outcome == AgentRunExecutionResult.DeadLetter)
                {
                    await MarkDeadLetteredAsync(message.AgentRunId, stoppingToken);
                }

                LogDeadLettered(message.AgentRunId, outcome);
                await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, stoppingToken);
                break;
            case AgentRunAckAction.None:
                break;
        }
    }

    // Best effort: when the database is what failed, the run stays Running and the sweeper interrupts it once its heartbeat is
    // stale (R2: no run stays Running for ever).
    private async Task MarkDeadLetteredAsync(AgentRunId runId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var executor = scope.ServiceProvider.GetRequiredService<AgentRunExecutor>();
            if (await executor.FailDeadLetteredAsync(runId, Now, cancellationToken))
            {
                LogMarkedFailed(runId);
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogMarkFailedFailed(exception.GetType().Name, runId);
        }
    }

    private static bool WasDeadLettered(BasicDeliverEventArgs delivery) =>
        delivery.BasicProperties.Headers is { } headers && headers.ContainsKey("x-death");

    private DateTimeOffset Now() => clock.GetUtcNow();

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

    [LoggerMessage(Level = LogLevel.Warning, Message = "The agent run queue subscription was lost; subscribing again")]
    private partial void LogSubscriptionLost();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not close an agent run consumer channel ({ExceptionType})")]
    private partial void LogChannelDisposeFailed(string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejecting poison agent run message {DeliveryTag}")]
    private partial void LogPoisonMessage(Exception exception, ulong deliveryTag);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Agent run {AgentRunId} execution failed ({ExceptionType}), delivery attempt {Attempt}")]
    private partial void LogAttemptFailed(string exceptionType, int attempt, AgentRunId agentRunId);

    // Development only (see the call site).
    [LoggerMessage(Level = LogLevel.Debug, Message = "Agent run {AgentRunId} execution failure detail")]
    private partial void LogAttemptFailedDetail(Exception exception, AgentRunId agentRunId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Agent run {AgentRunId} message attempt {Attempt}: {Result}")]
    private partial void LogHandled(AgentRunId agentRunId, int attempt, AgentRunExecutionResult result);

    [LoggerMessage(Level = LogLevel.Error, Message = "Dead-lettering agent run {AgentRunId} ({Result})")]
    private partial void LogDeadLettered(AgentRunId agentRunId, AgentRunExecutionResult result);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Agent run {AgentRunId} marked failed after dead-lettering")]
    private partial void LogMarkedFailed(AgentRunId agentRunId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not mark agent run {AgentRunId} failed ({ExceptionType})")]
    private partial void LogMarkFailedFailed(string exceptionType, AgentRunId agentRunId);
}
