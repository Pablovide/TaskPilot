using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Queries;
using TaskPilot.Domain.Tasks.Commands;
using TaskPilot.Domain.Tasks.Queries;

namespace TaskPilot.Domain;

public static class DomainServiceCollectionExtensions
{
    public static IServiceCollection AddDomain(this IServiceCollection services)
    {
        services.AddSingleton(new AuthOptions());
        services.AddScoped<AuthService>();
        services.AddScoped<BootstrapAdminService>();
        services.AddScoped<UserCommands>();
        services.AddScoped<UserQueries>();
        services.AddScoped<ProjectQueries>();
        services.AddScoped<BoardQueries>();
        services.AddScoped<TaskQueries>();
        services.AddScoped<ProjectAccessGuard>();
        services.AddScoped<TaskWriteGuard>();
        services.AddScoped<TaskCommands>();
        services.AddScoped<CommentCommands>();
        return services;
    }
}
