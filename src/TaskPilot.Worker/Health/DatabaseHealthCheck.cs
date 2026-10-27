using Microsoft.Extensions.Diagnostics.HealthChecks;
using TaskPilot.Infrastructure.Persistence;
using InfrastructureDatabaseHealthCheck = TaskPilot.Infrastructure.Health.DatabaseHealthCheck;

namespace TaskPilot.Worker.Health;

public sealed class DatabaseHealthCheck(TaskPilotDbContext dbContext) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        await new InfrastructureDatabaseHealthCheck(dbContext).CheckHealthAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("Database unavailable.");
}
