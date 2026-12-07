using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Controllers.Tasks;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.Commands;
using TaskPilot.Domain.Tasks.Queries;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Api.Tests.Http;

/// <summary>
/// The AssignTask endpoint over HTTP (C12, C20): the real <c>TasksController</c> and <c>TaskCommands</c> on the
/// <see cref="AgentApiStore"/>, with a scripted <see cref="IAgentAssignment"/> standing in for the hand-over service.
/// </summary>
internal sealed class AssignTaskHarness : IAsyncDisposable
{
    private readonly WebApplication _app;

    private AssignTaskHarness(WebApplication app, HttpClient client, AgentApiStore store, ScriptedAgentAssignment agent)
    {
        _app = app;
        Client = client;
        Store = store;
        Agent = agent;
    }

    public HttpClient Client { get; }

    public AgentApiStore Store { get; }

    public ScriptedAgentAssignment Agent { get; }

    public static async Task<AssignTaskHarness> StartAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Issuer"] = AgentApiHarness.Issuer,
            ["Jwt:Audience"] = AgentApiHarness.Audience,
            ["Jwt:SigningKey"] = AgentApiHarness.SigningKey,
        });
        var store = new AgentApiStore();
        var agent = new ScriptedAgentAssignment(store);
        builder.Services.AddControllers().AddApplicationPart(typeof(TasksController).Assembly)
            .ConfigureApiBehaviorOptions(o => o.InvalidModelStateResponseFactory = ValidationProblemFactory.Create)
            .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        builder.Services.AddSingleton(store);
        builder.Services.AddSingleton<IProjectRepository>(store);
        builder.Services.AddSingleton<ITaskItemRepository>(store);
        builder.Services.AddSingleton<IProjectAccessService>(store);
        builder.Services.AddSingleton<IRefinementRoundRepository>(store);
        builder.Services.AddSingleton<IAgentRunRepository>(store);
        builder.Services.AddSingleton<IAiProviderConfigRepository>(store);
        builder.Services.AddSingleton<IOptimisticUnitOfWork>(store);
        builder.Services.AddSingleton<ITaskReadStore>(new StoreTaskReadStore(store));
        builder.Services.AddSingleton<IAgentAssignment>(agent);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<ProjectAccessGuard>();
        builder.Services.AddScoped<TaskWriteGuard>();
        builder.Services.AddScoped<TaskCommands>();
        builder.Services.AddScoped<TaskQueries>();
        builder.Services.AddTaskPilotAuth(builder.Configuration);
        foreach (var hosted in builder.Services.Where(d => d.ServiceType == typeof(IHostedService)).ToList())
        {
            builder.Services.Remove(hosted);
        }

        var app = builder.Build();
        app.UseTaskPilotAuth();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new AssignTaskHarness(app, new HttpClient { BaseAddress = new Uri(address) }, store, agent);
    }

    public HttpRequestMessage Assign(string json, string ifMatch = "\"1\"")
    {
        var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/tasks/{Store.Task.Id.Value}/assignee")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AgentApiHarness.Token(Store.User.Value));
        request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        return request;
    }

    public ValueTask DisposeAsync()
    {
        Client.Dispose();
        return new ValueTask(_app.DisposeAsync().AsTask());
    }
}

/// <summary>The hand-over port: answers the scripted error, or queues a Pipeline run and answers the task with it.</summary>
internal sealed class ScriptedAgentAssignment(AgentApiStore store) : IAgentAssignment
{
    public DomainError? Error { get; set; }

    public AssignTaskInput? Received { get; private set; }

    public async Task<Result<AssignTaskResult>> AssignAsync(
        TaskItemId taskId, long expectedVersion, AssignTaskInput input, CommandUser user, DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        Received = input;
        if (Error is { } error)
        {
            return Result.Failure<AssignTaskResult>(error);
        }

        var run = AgentRun.Queue(taskId, AgentRunKind.Pipeline, 4000, RunLimits.Default, user.Actor, now).Value;
        store.Runs.Add(run);
        var model = await new StoreTaskReadStore(store).GetAsync(taskId.Value, user.UserId.Value, user.IsAdmin, cancellationToken);
        return Result.Success(new AssignTaskResult(model!, input.Assignee.IsAgent ? run : null));
    }
}

/// <summary>A read store answering a model of the store's task.</summary>
internal sealed class StoreTaskReadStore(AgentApiStore store) : ITaskReadStore
{
    public Task<TaskDetailReadModel?> GetAsync(Guid taskId, Guid userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var task = store.Task;
        return Task.FromResult(task.Id.Value != taskId ? null : new TaskDetailReadModel(
            task.Id.Value, task.ProjectId.Value, "Alpha", "ALP", "ALP-1", 1, task.Title, task.Description, task.Status, task.Position, 2,
            task.Reporter.Kind, task.Reporter.UserId?.Value, "Reporter", task.Assignee?.Kind, task.Assignee?.UserId?.Value, null,
            task.Score?.Value, task.WorkingBranch?.Value, task.Blocked is not null, null, null, task.ReportedAt, task.UpdatedAt,
            task.ResolvedAt, [], []));
    }

    public Task<IReadOnlyList<CommentReadModel>?> ListCommentsAsync(
        Guid taskId, Guid userId, bool isAdmin, int skip, int take, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<CommentReadModel?> GetCommentAsync(
        Guid taskId, Guid commentId, Guid userId, bool isAdmin, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<IReadOnlyList<ActivityEntryReadModel>?> ListActivityAsync(
        Guid taskId, Guid userId, bool isAdmin, int skip, int take, CancellationToken cancellationToken) => throw new NotSupportedException();
}
