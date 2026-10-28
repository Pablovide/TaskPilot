using Microsoft.EntityFrameworkCore;
using TaskPilot.Infrastructure.Persistence;

namespace TaskPilot.Infrastructure.Health;

public sealed class DatabaseHealthCheck(TaskPilotDbContext dbContext) : IDependencyProbe
{
    public async Task<bool> CheckHealthAsync(CancellationToken cancellationToken = default)
    {
        try { return await dbContext.Database.CanConnectAsync(cancellationToken); }
        catch { return false; }
    }
}
