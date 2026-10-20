using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Infrastructure.Persistence.Repositories.Identity;

/// <summary>Registration hook of the Identity module; the owning workstream registers its repositories here (scoped).</summary>
internal static class IdentityRepositoryRegistration
{
    public static IServiceCollection AddIdentityRepositories(this IServiceCollection services)
    {
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ITeamRepository, TeamRepository>();
        return services;
    }
}
