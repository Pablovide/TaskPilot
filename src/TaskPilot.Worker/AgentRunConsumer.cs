using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Infrastructure.Messaging;

namespace TaskPilot.Worker;

public sealed partial class AgentRunConsumer(
    RabbitMqConnection connection,
    IServiceScopeFactory scopeFactory,
    ILogger<AgentRunConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var delay = TimeSpan.FromSeconds(1);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var channel = await connection.GetChannelAsync(stoppingToken);
                await channel.BasicQosAsync(0, 1, global: false, stoppingToken);
                var consumer = new AsyncEventingBasicConsumer(channel);
                consumer.ReceivedAsync += HandleDeliveryAsync;
                await channel.BasicConsumeAsync(AgentMessaging.Queue, autoAck: false, consumer, stoppingToken);
                File.WriteAllText("/tmp/taskpilot-worker-ready", "ready");
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception)
            {
                LogBrokerRetry(exception, delay);
                try { await Task.Delay(delay, stoppingToken); }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, 30));
            }
        }

        async Task HandleDeliveryAsync(object sender, BasicDeliverEventArgs delivery)
        {
            var channel = ((AsyncEventingBasicConsumer)sender).Channel;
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

            await using var scope = scopeFactory.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IAgentRunRepository>();
            var run = await repository.GetByIdAsync(AgentRunId.From(message.AgentRunId.Value), stoppingToken);
            if (run is null)
            {
                LogUnknownRun(message.AgentRunId);
                await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, stoppingToken);
                return;
            }

            LogReceivedRun(run.Id, message.Attempt, run.Status);
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, stoppingToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Worker broker connection failed; retrying in {Delay}")]
    private partial void LogBrokerRetry(Exception exception, TimeSpan delay);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejecting poison agent run message {DeliveryTag}")]
    private partial void LogPoisonMessage(Exception exception, ulong deliveryTag);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejecting unknown agent run {AgentRunId}")]
    private partial void LogUnknownRun(AgentRunId agentRunId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Received agent run {AgentRunId} attempt {Attempt} status {Status}")]
    private partial void LogReceivedRun(AgentRunId agentRunId, int attempt, AgentRunStatus status);
}
