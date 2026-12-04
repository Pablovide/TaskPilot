using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TaskPilot.Domain.Tasks.Commands;

namespace TaskPilot.Domain.Agents.Handover;

/// <summary>Registers <see cref="AgentHandoverService"/> as the Tasks module's <see cref="IAgentAssignment"/> (C12); called by <c>AddDomain</c>.</summary>
public static class AgentHandoverServiceCollectionExtensions
{
    public static IServiceCollection AddAgentHandover(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<IAgentAssignment, AgentHandoverService>();
        return services;
    }
}
