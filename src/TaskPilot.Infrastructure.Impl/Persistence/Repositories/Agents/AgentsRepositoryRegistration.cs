using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Infrastructure.Persistence.Repositories.Agents;

/// <summary>Registration hook of the Agents module; the owning workstream registers its repositories here (scoped).</summary>
internal static class AgentsRepositoryRegistration
{
    public static IServiceCollection AddAgentsRepositories(this IServiceCollection services)
    {
        services.AddScoped<IAiProviderConfigRepository, AiProviderConfigRepository>();
        services.AddScoped<IRefinementRoundRepository, RefinementRoundRepository>();
        services.AddScoped<IAgentRunRepository, AgentRunRepository>();
        services.AddScoped<IAgentDeliveryRepository, AgentDeliveryRepository>();
        return services;
    }
}
