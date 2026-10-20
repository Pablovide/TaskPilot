using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Infrastructure.Persistence.Repositories.Projects;

/// <summary>Registration hook of the Projects module; the owning workstream registers its repositories here (scoped).</summary>
internal static class ProjectsRepositoryRegistration
{
    public static IServiceCollection AddProjectsRepositories(this IServiceCollection services)
    {
        services.AddScoped<IProjectRepository, ProjectRepository>();
        return services;
    }
}
