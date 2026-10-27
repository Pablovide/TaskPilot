using Microsoft.Extensions.Diagnostics.HealthChecks;
using TaskPilot.Infrastructure.Messaging;
using InfrastructureRabbitMqHealthCheck = TaskPilot.Infrastructure.Health.RabbitMqHealthCheck;

namespace TaskPilot.Worker.Health;

public sealed class RabbitMqHealthCheck(RabbitMqConnection connection) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        await new InfrastructureRabbitMqHealthCheck(connection).CheckHealthAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("RabbitMQ unavailable.");
}
