using Microsoft.Extensions.Hosting;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Storage;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Api.Hosting;

public sealed partial class AttachmentOrphanCleanup(IServiceScopeFactory scopeFactory, ILogger<AttachmentOrphanCleanup> logger,
    TimeProvider timeProvider) : IHostedService
{
    private static readonly TimeSpan GracePeriod = TimeSpan.FromMinutes(10);

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var removed = 0;
        try
        {
            using var scope = scopeFactory.CreateScope();
            var storage = scope.ServiceProvider.GetRequiredService<IAttachmentStorage>();
            var tasks = scope.ServiceProvider.GetRequiredService<ITaskItemRepository>();
            var cutoff = timeProvider.GetUtcNow() - GracePeriod;
            foreach (var key in await storage.ListKeysAsync(cancellationToken))
            {
                if (key.StoredAt > cutoff || !TryTaskId(key.Key, out var taskId)) continue;
                var task = await tasks.GetByIdAsync(taskId, cancellationToken);
                if (task?.Attachments.Any(a => a.StorageKey == key.Key) == true) continue;
                await storage.DeleteAsync(key.Key, cancellationToken);
                removed++;
            }
            LogOrphansRemoved(logger, removed);
        }
        catch (Exception ex)
        {
            LogCleanupFailed(logger, ex);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private static bool TryTaskId(string key, out TaskItemId taskId)
    {
        taskId = default;
        var parts = key.Split('/');
        if (parts.Length != 3 || !Guid.TryParse(parts[1], out var value)) return false;
        taskId = TaskItemId.From(value);
        return true;
    }

    [LoggerMessage(EventId = 12, Level = LogLevel.Information, Message = "Attachment orphan cleanup removed {Count} files")]
    private static partial void LogOrphansRemoved(ILogger logger, int count);

    [LoggerMessage(EventId = 13, Level = LogLevel.Warning, Message = "Attachment orphan cleanup failed; startup will continue")]
    private static partial void LogCleanupFailed(ILogger logger, Exception exception);
}
