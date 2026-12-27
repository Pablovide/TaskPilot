using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>DI of the deliveries (ADR 0168).</summary>
public static class AgentDeliveryServiceCollectionExtensions
{
    /// <summary>The services of the Api: checks, retry and reads. Called by <c>AddDomain</c>.</summary>
    public static IServiceCollection AddAgentDeliveries(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<NewRunDeliveryCheck>();
        services.TryAddScoped<RetryAgentRunDeliveryService>();
        services.TryAddScoped<AgentDeliveryQueries>();
        return services;
    }

    /// <summary>
    /// The services that only the Worker can resolve: only it has <see cref="IDeliveryChangeBuilder"/>,
    /// <see cref="IRepositoryWriter"/> and <see cref="IPullRequestClient"/>.
    /// </summary>
    public static IServiceCollection AddAgentDeliveryWorker(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<AgentDeliveryService>();
        services.TryAddScoped<AgentDeliverySweep>();
        return services;
    }
}
