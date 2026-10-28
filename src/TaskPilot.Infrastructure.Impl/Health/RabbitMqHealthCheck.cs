using TaskPilot.Infrastructure.Messaging;

namespace TaskPilot.Infrastructure.Health;

public sealed class RabbitMqHealthCheck(RabbitMqConnection connection) : IDependencyProbe
{
    public async Task<bool> CheckHealthAsync(CancellationToken cancellationToken = default)
    {
        try { await connection.GetChannelAsync(cancellationToken); return true; }
        catch { return false; }
    }
}
