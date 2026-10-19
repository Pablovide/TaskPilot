using Microsoft.Extensions.DependencyInjection;

namespace TaskPilot.Infrastructure.Persistence.Repositories.Projects;

/// <summary>Registration hook of the Projects module; the owning workstream registers its repositories here (scoped).</summary>
internal static class ProjectsRepositoryRegistration
{
    public static IServiceCollection AddProjectsRepositories(this IServiceCollection services)
    {
        return services;
    }
}
