using Microsoft.Extensions.Diagnostics.HealthChecks;
using TaskPilot.Infrastructure.Persistence;

namespace TaskPilot.Api.Health;

public sealed class DatabaseHealthCheck(TaskPilotDbContext dbContext) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try { return await dbContext.Database.CanConnectAsync(cancellationToken) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("Database unavailable."); }
        catch (Exception exception) { return HealthCheckResult.Unhealthy("Database unavailable.", exception); }
    }
}
