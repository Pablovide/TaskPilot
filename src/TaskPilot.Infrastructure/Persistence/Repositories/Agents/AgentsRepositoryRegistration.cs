using Microsoft.Extensions.DependencyInjection;

namespace TaskPilot.Infrastructure.Persistence.Repositories.Agents;

/// <summary>Registration hook of the Agents module; the owning workstream registers its repositories here (scoped).</summary>
internal static class AgentsRepositoryRegistration
{
    public static IServiceCollection AddAgentsRepositories(this IServiceCollection services)
    {
        return services;
    }
}
