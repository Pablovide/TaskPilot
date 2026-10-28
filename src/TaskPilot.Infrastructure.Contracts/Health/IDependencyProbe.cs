namespace TaskPilot.Infrastructure.Health;

/// <summary>Framework-neutral reachability probe of an external dependency; hosts adapt it to <c>IHealthCheck</c>.</summary>
public interface IDependencyProbe
{
    Task<bool> CheckHealthAsync(CancellationToken cancellationToken = default);
}
