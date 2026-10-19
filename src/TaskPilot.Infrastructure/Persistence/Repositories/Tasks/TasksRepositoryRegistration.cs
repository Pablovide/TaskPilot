using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Infrastructure.Persistence.Repositories.Tasks;

/// <summary>Registration hook of the Tasks module; the owning workstream registers its repositories here (scoped).</summary>
internal static class TasksRepositoryRegistration
{
    public static IServiceCollection AddTasksRepositories(this IServiceCollection services)
    {
        services.AddScoped<ITaskItemRepository, TaskItemRepository>();
        services.AddScoped<IActivityEntryRepository, ActivityEntryRepository>();
        return services;
    }
}
