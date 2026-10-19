using Microsoft.Extensions.DependencyInjection;

namespace TaskPilot.Infrastructure.Persistence.Repositories.Tasks;

/// <summary>Registration hook of the Tasks module; the owning workstream registers its repositories here (scoped).</summary>
internal static class TasksRepositoryRegistration
{
    public static IServiceCollection AddTasksRepositories(this IServiceCollection services)
    {
        return services;
    }
}
