using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Storage;
using TaskPilot.Infrastructure.Ai;
using TaskPilot.Infrastructure.Ai.ClaudeCode;
using TaskPilot.Infrastructure.Attachments;
using TaskPilot.Infrastructure.Git;
using TaskPilot.Infrastructure.Identity;
using TaskPilot.Infrastructure.Messaging;
using TaskPilot.Infrastructure.Persistence;
using TaskPilot.Infrastructure.Persistence.Repositories.Agents;
using TaskPilot.Infrastructure.Persistence.Repositories.Identity;
using TaskPilot.Infrastructure.Persistence.Repositories.Projects;
using TaskPilot.Infrastructure.Persistence.Repositories.Tasks;
using TaskPilot.Infrastructure.PullRequests;
using TaskPilot.Infrastructure.Queries;
using TaskPilot.Infrastructure.Secrets;

namespace TaskPilot.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public const string ConnectionStringName = "TaskPilot";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured.");

        services.AddDbContext<TaskPilotDbContext>(options => options.UseNpgsql(
            connectionString, npgsql => npgsql.MigrationsHistoryTable(TaskPilotDbContext.MigrationsHistoryTable)));
        services.AddScoped<EfUnitOfWork>();
        // ADR 0159: both ports are the decorator that publishes the collected messages after the commit, never EfUnitOfWork itself.
        services.AddScoped<PostCommitMessages>();
        services.AddScoped<IPostCommitMessages>(sp => sp.GetRequiredService<PostCommitMessages>());
        services.AddScoped<IOptimisticUnitOfWork>(sp => new PostCommitUnitOfWork(
            sp.GetRequiredService<EfUnitOfWork>(), sp.GetRequiredService<PostCommitMessages>()));
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<IOptimisticUnitOfWork>());
        services.AddScoped<IDomainEventDispatcher, InProcessDomainEventDispatcher>();
        services.Configure<AttachmentOptions>(configuration.GetSection(AttachmentOptions.SectionName));
        services.AddSingleton<IAttachmentStorage, LocalFileAttachmentStorage>();

        return services
            .AddSingleton<TaskPilot.Domain.Projects.Repositories.IRepositoryUrlPolicy, RepositoryUrlPolicy>()
            .AddSingleton<TaskPilot.Domain.Projects.Repositories.IRepositoryCredentialProtector, RepositoryCredentialProtector>()
            .AddIdentityAdapters()
            .AddIdentityRepositories()
            .AddProjectsRepositories()
            .AddTasksRepositories()
            .AddAgentsRepositories()
            .AddAi(configuration)
            .AddAiSecretsAndPricing(configuration)
            .AddClaudeCode(configuration)
            .AddTaskPilotMessaging(configuration)
            .AddGitOptions(configuration)
            .AddRepositorySyncTiming()
            .AddAgentDeliveryTiming()
            .AddRepositoryCloneStore()
            .AddPullRequestAdapters(configuration)
            .AddReadQueries();
    }
}
