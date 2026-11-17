using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Identity.Queries;
using TaskPilot.Domain.Projects.Queries;
using TaskPilot.Domain.Tasks.Queries;

namespace TaskPilot.Infrastructure.Queries;

public static class QueriesServiceCollectionExtensions
{
    public static IServiceCollection AddReadQueries(this IServiceCollection services) => services
        .AddScoped<IProjectReadStore, ProjectReadStore>()
        .AddScoped<IBoardReadStore, BoardReadStore>()
        .AddScoped<ITaskReadStore, TaskReadStore>()
        .AddScoped<IUserReadStore, UserReadStore>();
}
