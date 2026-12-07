using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace TaskPilot.Domain.Agents.Choreography;

/// <summary>
/// Registers the scoped <see cref="PipelineFollowUps"/> note (C16); called by <c>AddDomain</c>. The handlers themselves are
/// registered by the domain event handler scan.
/// </summary>
public static class ChoreographyServiceCollectionExtensions
{
    public static IServiceCollection AddAgentChoreography(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<PipelineFollowUps>();
        return services;
    }
}
