using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Domain.Common.Messaging;

namespace TaskPilot.Worker;

/// <summary>
/// Hosted crash recovery of agent runs (R5, ADR 0116): runs <see cref="AgentRunSweep"/> at startup and every
/// <see cref="AgentRunSweepOptions.Interval"/>. A failed sweep is logged (exception type only) and the next tick tries again.
/// </summary>
public sealed partial class AgentRunSweeper(
    IServiceScopeFactory scopeFactory,
    AgentRunSweepOptions options,
    TimeProvider clock,
    ILogger<AgentRunSweeper> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Interval, clock);
        do
        {
            await SweepOnceAsync(stoppingToken);
        }
        while (await WaitForNextTickAsync(timer, stoppingToken));
    }

    private static async Task<bool> WaitForNextTickAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private async Task SweepOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var sweep = scope.ServiceProvider.GetRequiredService<AgentRunSweep>();
            var result = await sweep.SweepAsync(() => clock.GetUtcNow(), stoppingToken);
            if (result.Found > 0)
            {
                LogSwept(result.Found, result.Republished, result.Requeued, result.Cancelled, result.Failed, result.Skipped, result.Errors);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            LogSweepFailed(exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Agent run sweep: {Found} stale, {Republished} re-published, {Requeued} re-queued, {Cancelled} cancelled, {Failed} failed, {Skipped} skipped, {Errors} errors")]
    private partial void LogSwept(int found, int republished, int requeued, int cancelled, int failed, int skipped, int errors);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Agent run sweep failed ({ExceptionType})")]
    private partial void LogSweepFailed(string exceptionType);
}
