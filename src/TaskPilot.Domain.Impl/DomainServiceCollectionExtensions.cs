using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Projects.Commands;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Queries;
using TaskPilot.Domain.Projects.Repositories;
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
        services.AddScoped<ProjectDetailQueries>();
        services.AddScoped<ProjectCommands>();
        services.AddScoped<TeamQueries>();
        services.AddScoped<TeamCommands>();
        services.AddScoped<BoardQueries>();
        services.AddScoped<TaskQueries>();
        services.AddScoped<ProjectAccessGuard>();
        services.AddScoped<ProjectRepositoryService>();
        services.AddScoped<TaskWriteGuard>();
        services.AddScoped<TaskCommands>();
        services.AddScoped<CommentCommands>();
        services.AddScoped<AttachmentCommands>();
        services.AddScoped<LinkCommands>();
        services.AddScoped<AiProviderQueries>();
        services.AddScoped<AiProviderCommands>();
        services.AddScoped<AiProviderTester>();
        services.AddDomainEventHandlers(typeof(DomainServiceCollectionExtensions).Assembly);
        return services;
    }
}
