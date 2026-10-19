using Microsoft.Extensions.DependencyInjection;

namespace TaskPilot.Infrastructure.Persistence.Repositories.Identity;

/// <summary>Registration hook of the Identity module; the owning workstream registers its repositories here (scoped).</summary>
internal static class IdentityRepositoryRegistration
{
    public static IServiceCollection AddIdentityRepositories(this IServiceCollection services)
    {
        return services;
    }
}
