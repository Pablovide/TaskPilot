using Microsoft.Extensions.Logging;

namespace TaskPilot.Worker;

public partial class Worker(ILogger<Worker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        LogStarted(DateTimeOffset.Now);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "TaskPilot.Worker started at: {StartedAt}")]
    private partial void LogStarted(DateTimeOffset startedAt);
}
