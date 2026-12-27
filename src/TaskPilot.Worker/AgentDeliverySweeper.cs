using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Common.Messaging;

namespace TaskPilot.Worker;

/// <summary>
/// Runs <see cref="AgentDeliverySweep"/> at startup and every <see cref="AgentRunSweepOptions.Interval"/> (ADR 0168). A failed sweep
/// is logged (exception type only) and the next tick tries again.
/// </summary>
public sealed partial class AgentDeliverySweeper(
    IServiceScopeFactory scopeFactory,
    AgentRunSweepOptions options,
    TimeProvider clock,
    ILogger<AgentDeliverySweeper> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Interval, clock);
        try
        {
            do
            {
                await SweepOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task SweepOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var sweep = scope.ServiceProvider.GetRequiredService<AgentDeliverySweep>();
            var result = await sweep.SweepAsync(clock.GetUtcNow, stoppingToken);
            if (result.Found > 0)
            {
                LogSwept(result.Found, result.Restarted, result.Stopped, result.Skipped, result.Errors);
            }
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            LogSweepFailed(exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Delivery sweep: {Found} stale, {Restarted} restarted, {Stopped} stopped, {Skipped} skipped, {Errors} errors")]
    private partial void LogSwept(int found, int restarted, int stopped, int skipped, int errors);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Delivery sweep failed ({ExceptionType})")]
    private partial void LogSweepFailed(string exceptionType);
}
