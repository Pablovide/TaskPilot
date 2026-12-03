using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Controllers.Projects;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Repositories;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Git;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Api.Tests.Http;

internal sealed class RepositoryApiHarness : IAsyncDisposable
{
    private readonly WebApplication _app;
    private RepositoryApiHarness(WebApplication app, HttpClient client, Guid projectId)
    {
        _app = app;
        Client = client;
        ProjectId = projectId;
    }

    public HttpClient Client { get; }
    public Guid ProjectId { get; }

    public static async Task<RepositoryApiHarness> StartAsync()
    {
        var projectName = ProjectName.Create("Repository test").Value;
        var key = ProjectKey.Create("RP").Value;
        var projects = new ProjectRepository();
        var project = Project.Create(projectName, key, null, false, DateTimeOffset.UtcNow).Value;
        projects.Items.Add(project);
        var config = new Dictionary<string, string?>
        {
            ["Jwt:Issuer"] = AiProviderHarness.Issuer,
            ["Jwt:Audience"] = AiProviderHarness.Audience,
            ["Jwt:SigningKey"] = AiProviderHarness.SigningKey,
            ["Git:AllowedHosts"] = "github.com,gitlab.com",
        };
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(config);
        builder.Services.AddControllers().AddApplicationPart(typeof(ProjectRepositoryController).Assembly)
            .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = ValidationProblemFactory.Create);
        builder.Services.AddSingleton(projects);
        builder.Services.AddSingleton<IProjectRepository>(projects);
        builder.Services.AddSingleton<IProjectAccessService, AllowProjectAccess>();
        builder.Services.AddSingleton<ITaskItemRepository, EmptyTaskRepository>();
        builder.Services.AddSingleton<IOptimisticUnitOfWork, FakeUnitOfWork>();
        builder.Services.AddSingleton<IRepositorySyncDispatcher, FakeDispatcher>();
        builder.Services.AddSingleton<IRepositoryCredentialProtector, FakeCredentialProtector>();
        builder.Services.Configure<GitOptions>(builder.Configuration.GetSection(GitOptions.SectionName));
        builder.Services.AddSingleton<IRepositoryUrlPolicy, RepositoryUrlPolicy>();
        builder.Services.AddRepositorySyncTiming();
        builder.Services.AddScoped<ProjectAccessGuard>();
        builder.Services.AddScoped<ProjectRepositoryService>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddTaskPilotAuth(builder.Configuration);
        foreach (var descriptor in builder.Services.Where(d => d.ServiceType == typeof(IHostedService)).ToList())
            builder.Services.Remove(descriptor);
        var app = builder.Build();
        app.UseTaskPilotAuth();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new RepositoryApiHarness(app, new HttpClient { BaseAddress = new Uri(address) }, project.Id.Value);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private sealed class ProjectRepository : IProjectRepository
    {
        public List<Project> Items { get; } = [];
        public Task<Project?> GetByIdAsync(ProjectId id, CancellationToken cancellationToken = default) => Task.FromResult(Items.FirstOrDefault(p => p.Id == id));
        public Task AddAsync(Project project, CancellationToken cancellationToken = default) { Items.Add(project); return Task.CompletedTask; }
        public Task<bool> ExistsByKeyAsync(ProjectKey key, CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<IReadOnlyList<Project>> GetAccessibleToTeamsAsync(IReadOnlyCollection<TeamId> teamIds, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Project>>([]);
        public Task UpdateAsync(Project project, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<Project>> GetAccessibleToUserAsync(UserId userId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Project>>([]);
    }

    private sealed class AllowProjectAccess : IProjectAccessService
    {
        public Task<bool> CanAccessAsync(ProjectId projectId, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<bool> CanUserAccessAsync(ProjectId projectId, UserId userId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private sealed class EmptyTaskRepository : ITaskItemRepository
    {
        public Task<TaskItem?> GetByIdAsync(TaskItemId id, CancellationToken cancellationToken = default) => Task.FromResult<TaskItem?>(null);
        public Task AddAsync(TaskItem taskItem, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task UpdateAsync(TaskItem taskItem, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<TaskItem>> GetByProjectAsync(ProjectId projectId, TaskStatus? status = null, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<TaskItem>>([]);
        public Task<decimal?> GetMaxPositionAsync(ProjectId projectId, TaskStatus status, CancellationToken cancellationToken = default) => Task.FromResult<decimal?>(null);
        public Task<TaskItem?> GetByNumberAsync(ProjectId projectId, TaskNumber number, CancellationToken cancellationToken = default) => Task.FromResult<TaskItem?>(null);
    }

    private sealed class FakeUnitOfWork : IOptimisticUnitOfWork
    {
        public long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate) where TId : notnull => 1;
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(1);
        public Task<Result> SaveChangesAsync<TId>(AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken cancellationToken = default) where TId : notnull => SaveCheckedAsync(cancellationToken);
        public Task<Result> SaveCheckedAsync(CancellationToken cancellationToken = default) => Task.FromResult(Result.Success());
        public void DiscardChanges() { }
    }

    private sealed class FakeDispatcher : IRepositorySyncDispatcher
    {
        public Task DispatchAsync(SyncRepository message, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DispatchAsync(DeleteRepositoryClone message, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeCredentialProtector : IRepositoryCredentialProtector
    {
        public Result<EncryptedSecret> Protect(string plaintext) => EncryptedSecret.Create("test-ciphertext:" + plaintext);
    }
}
