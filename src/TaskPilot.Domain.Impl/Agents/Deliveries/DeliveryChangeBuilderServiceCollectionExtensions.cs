using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Domain.Agents.Deliveries;

public static class DeliveryChangeBuilderServiceCollectionExtensions
{
    /// <summary>Registers the builder in the Worker only: it needs the clones (<see cref="IRepositoryFileReader"/>) and <see cref="PipelineOptions"/>.</summary>
    public static IServiceCollection AddDeliveryChangeBuilder(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IDeliveryChangeBuilder, DeliveryChangeBuilder>();
        return services;
    }
}
