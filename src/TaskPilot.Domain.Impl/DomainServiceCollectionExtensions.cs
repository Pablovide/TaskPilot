using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Agents.Choreography;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Handover;
using TaskPilot.Domain.Agents.Memory;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Projects.Commands;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Queries;
using TaskPilot.Domain.Projects.Repositories;
using TaskPilot.Domain.Projects.Repositories.Sync;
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
        services.AddSingleton(AnalystOptions.Default);
        services.AddScoped<AnalystRunQueuer>();
        services.AddScoped<AgentRunCommands>();
        services.AddScoped<TaskPilot.Domain.Agents.Retry.RetryAgentRunService>();
        services.AddScoped<AgentRunQueries>();
        services.AddScoped<RefinementCommands>();
        services.AddScoped<RefinementQueries>();
        // Tasks 3.7/3.8 (WS1): the hand-over port of AssignTask (C12), the task memory provider (C17) and the follow-up note of
        // the choreography handlers (C16).
        services.AddAgentHandover();
        services.AddAgentDeliveries();
        services.AddTaskMemory();
        services.AddAgentChoreography();
        services.AddScoped<TaskSummaryCommands>();
        services.AddScoped<TaskSummaryQueries>();
        // DECISION (3.5b WS2): a factory, because only the Worker resolves the handler and only the Worker has its ports (the Api must
        // not fail its start-up validation for it). Registered by Type: a typed lambda would put a Projects type in a signature here.
        services.AddScoped(typeof(RepositorySyncHandler), CreateRepositorySyncHandler);
        services.AddDomainEventHandlers(typeof(DomainServiceCollectionExtensions).Assembly);
        return services;
    }

    private static object CreateRepositorySyncHandler(IServiceProvider provider) =>
        ActivatorUtilities.CreateInstance<RepositorySyncHandler>(provider);
}
