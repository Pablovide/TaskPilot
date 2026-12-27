using Microsoft.Extensions.Configuration;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Controllers.Agents;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Memory;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Secrets;

namespace TaskPilot.Api.Tests.Http;

internal sealed class AgentApiHarness : IAsyncDisposable
{
    public const string Issuer = "taskpilot-test";
    public const string Audience = "taskpilot-test-web";
    public const string SigningKey = "0123456789abcdef0123456789abcdef-test-only";
    private readonly WebApplication _app;
    private AgentApiHarness(WebApplication app, HttpClient client, AgentApiStore store) { _app = app; Client = client; Store = store; }
    public HttpClient Client { get; }
    public AgentApiStore Store { get; }

    public static async Task<AgentApiHarness> StartAsync()
    {
        var builder = WebApplication.CreateBuilder(); builder.Logging.ClearProviders(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Issuer"] = Issuer, ["Jwt:Audience"] = Audience, ["Jwt:SigningKey"] = SigningKey });
        var store = new AgentApiStore();
        builder.Services.AddControllers().AddApplicationPart(typeof(AgentRunsController).Assembly)
            .ConfigureApiBehaviorOptions(o => o.InvalidModelStateResponseFactory = ValidationProblemFactory.Create)
            .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        builder.Services.AddSingleton(store);
        builder.Services.AddSingleton<IProjectRepository>(store); builder.Services.AddSingleton<ITaskItemRepository>(store);
        builder.Services.AddSingleton<IProjectAccessService>(store); builder.Services.AddSingleton<IRefinementRoundRepository>(store);
        builder.Services.AddSingleton<IAgentRunRepository>(store); builder.Services.AddSingleton<IAiProviderConfigRepository>(store);
        builder.Services.AddSingleton<IOptimisticUnitOfWork>(store); builder.Services.AddSingleton<IAgentRunDispatcher>(store);
        builder.Services.AddSingleton<IAgentRunLog>(store); builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(AnalystOptions.Default); builder.Services.AddSingleton(PipelineOptions.Default);
        builder.Services.AddScoped<TaskPilot.Domain.Agents.Retry.RetryAgentRunService>();
        builder.Services.AddSingleton<IAgentDeliveryRepository>(store.Deliveries); builder.Services.AddSingleton<IPostCommitMessages>(store.Messages);
        builder.Services.AddSingleton(new AgentDeliveryTiming(TimeSpan.FromMinutes(14), TimeSpan.FromSeconds(30)));
        builder.Services.AddScoped<NewRunDeliveryCheck>(); builder.Services.AddScoped<AgentDeliveryQueries>(); builder.Services.AddScoped<RetryAgentRunDeliveryService>();
        builder.Services.AddScoped<ProjectAccessGuard>(); builder.Services.AddScoped<AnalystRunQueuer>();
        builder.Services.AddScoped<AgentRunCommands>(); builder.Services.AddScoped<AgentRunQueries>();
        builder.Services.AddScoped<RefinementCommands>(); builder.Services.AddScoped<RefinementQueries>();
        builder.Services.AddScoped<TaskSummaryCommands>(); builder.Services.AddScoped<TaskSummaryQueries>();
        builder.Services.AddTaskPilotAuth(builder.Configuration);
        foreach (var hosted in builder.Services.Where(d => d.ServiceType == typeof(IHostedService)).ToList()) builder.Services.Remove(hosted);
        var app = builder.Build(); app.UseTaskPilotAuth(); app.UseAuthorization(); app.MapControllers(); await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new AgentApiHarness(app, new HttpClient { BaseAddress = new Uri(address) }, store);
    }

    public static string Token(Guid userId) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = Issuer,
        Audience = Audience,
        Expires = DateTime.UtcNow.AddMinutes(10),
        SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)), SecurityAlgorithms.HmacSha256),
        Claims = new Dictionary<string, object> { ["sub"] = userId.ToString(), ["role"] = "Member" },
    });

    public HttpRequestMessage Request(HttpMethod method, string path, string? json = null)
    {
        var request = new HttpRequestMessage(method, "/api/v1/" + path); request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(Store.User.Value));
        if (json is not null) request.Content = new StringContent(json, Encoding.UTF8, "application/json"); return request;
    }
    public ValueTask DisposeAsync() { Client.Dispose(); return new ValueTask(_app.DisposeAsync().AsTask()); }
}

internal sealed class AgentApiStore : IProjectRepository, ITaskItemRepository, IProjectAccessService,
    IRefinementRoundRepository, IAgentRunRepository, IAiProviderConfigRepository, IOptimisticUnitOfWork,
    IAgentRunDispatcher, IAgentRunLog
{
    public readonly UserId User = UserId.New();
    public readonly Project Project = Project.Create(ProjectName.Create("Alpha").Value, ProjectKey.Create("ALP").Value, null, false, DateTimeOffset.UtcNow).Value;
    public readonly TaskItem Task;
    public readonly List<RefinementRound> Rounds = [];
    public readonly List<AgentRun> Runs = [];
    public readonly StoredDeliveries Deliveries = new();
    public readonly SentMessages Messages = new();
    public readonly List<AgentRunId> Published = [];
    public bool CanAccess { get; set; } = true;
    public AiProviderConfig? Provider { get; set; }
    public AgentApiStore()
    {
        Task = TaskItem.Create(Project.Id, TaskNumber.Create(1).Value, "Task", "Description", Actor.Human(User), 1m, DateTimeOffset.UtcNow).Value;
        Provider = AiProviderConfig.Configure(ProviderKind.Ollama, "test", new Uri("http://localhost:11434"), null, 4000, User, Role.Admin, DateTimeOffset.UtcNow).Value;
    }
    public RefinementRound AddRound(int count = 1, bool answered = false, RefinementOutcome outcome = RefinementOutcome.Open)
    {
        var q = Enumerable.Range(0, count).Select(i => new QuestionDraft($"Question {i}", CommentId.New())).ToList();
        var r = RefinementRound.Create(Task.Id, Rounds.Count, 3, Rounds.Count, AnalystOptions.DefaultMaxManualRounds, false, Score.Create(5).Value, q, "Rationale.", AgentRunId.New(), DateTimeOffset.UtcNow).Value;
        Rounds.Add(r); if (answered) foreach (var question in r.Questions) r.AnswerQuestion(question.Id, CommentId.New(), DateTimeOffset.UtcNow);
        if (outcome != RefinementOutcome.Open) r.Evaluate(outcome, Score.Create(5).Value, "Ready.", AgentRunId.New(), DateTimeOffset.UtcNow);
        return r;
    }
    public AgentRun AddRun(bool terminal = false)
    {
        var r = AgentRun.Queue(Task.Id, AgentRunKind.Analyst, 4000, RunLimits.Default, Actor.Human(User), DateTimeOffset.UtcNow).Value;
        if (terminal) { r.Start(DateTimeOffset.UtcNow); r.Succeed(null, DateTimeOffset.UtcNow); }
        Runs.Add(r); return r;
    }
    public AgentRun AddPipelineRun(bool proposal = false, bool includeImplementer = false)
    {
        var now = DateTimeOffset.UtcNow;
        var run = AgentRun.Queue(Task.Id, AgentRunKind.Pipeline, 4000, RunLimits.Default, Actor.Human(User), now).Value;
        run.Start(now);
        run.RecordBase(new string('a', 40), BranchName.Create("work").Value);
        run.RecordStage(PipelineStage.Planner, """{"plan":"Plan","steps":["step"],"filesToRead":[],"filesToChange":["README"],"missingContext":null}""", StageOutcome.Pass, ReviewFindingKinds.None, TokenUsage.Zero, now);
        if (includeImplementer || proposal)
        {
            run.RecordStage(PipelineStage.Implementer, """{"edits":[{"path":"README","kind":"modify","search":"secret source","replace":"private replacement","content":null}],"notes":"notes","missingContext":null}""", StageOutcome.Pass, ReviewFindingKinds.None, TokenUsage.Zero, now);
        }
        if (proposal)
        {
            run.RecordStage(PipelineStage.Reviewer, """{"outcome":"pass","findings":[],"rationale":"Looks good","comments":[]}""", StageOutcome.Pass, ReviewFindingKinds.None, TokenUsage.Zero, now);
            var change = ChangeProposal.Create("Plan", "", "--- a/README\n+++ b/README\n@@ -1 +1 @@\n-old\n+new\n", ChangeProposal.TestsNotExecuted,
                "[{\"path\":\"README\",\"kind\":\"modify\",\"search\":\"old\",\"replace\":\"new\",\"content\":null}]", new string('a', 40), BranchName.Create("work").Value, now).Value;
            run.Succeed(change, now);
        }
        Runs.Add(run);
        return run;
    }
    /// <summary>A Succeeded run of the Full profile (9b): five stages, design notes and the static-validation line.</summary>
    public AgentRun AddFullPipelineRun()
    {
        var now = DateTimeOffset.UtcNow;
        var run = AgentRun.Queue(Task.Id, AgentRunKind.Pipeline, 4000, RunLimits.Create(profile: PipelineProfile.Full).Value, Actor.Human(User), now).Value;
        run.Start(now);
        run.RecordBase(new string('a', 40), BranchName.Create("work").Value);
        run.RecordStage(PipelineStage.Planner, """{"plan":"Plan","steps":["step"],"filesToRead":[],"filesToChange":["README"],"missingContext":null}""", StageOutcome.Pass, ReviewFindingKinds.None, TokenUsage.Zero, now);
        run.RecordStage(PipelineStage.Architect, """{"designNotes":"Keep the greeting on one line."}""", StageOutcome.Pass, ReviewFindingKinds.None, TokenUsage.Zero, now);
        run.RecordStage(PipelineStage.Implementer, """{"edits":[{"path":"README","kind":"modify","search":"old","replace":"new","content":null}],"notes":"notes","missingContext":null}""", StageOutcome.Pass, ReviewFindingKinds.None, TokenUsage.Zero, now);
        run.RecordStage(PipelineStage.Reviewer, """{"outcome":"pass","findings":[],"rationale":"Looks good","comments":[]}""", StageOutcome.Pass, ReviewFindingKinds.None, TokenUsage.Zero, now);
        run.RecordStage(PipelineStage.Tester, """{"outcome":"pass","testSummary":"The greeting is traced."}""", StageOutcome.Pass, ReviewFindingKinds.None, TokenUsage.Zero, now);
        run.Succeed(ChangeProposal.Create("Plan", "Keep the greeting on one line.", "--- a/README\n+++ b/README\n@@ -1 +1 @@\n-old\n+new\n",
            ChangeProposal.StaticValidationOnly + "\n\nThe greeting is traced.", "[{\"path\":\"README\",\"kind\":\"modify\",\"search\":\"old\",\"replace\":\"new\",\"content\":null}]",
            new string('a', 40), BranchName.Create("work").Value, now).Value, now);
        Runs.Add(run);
        return run;
    }
    public Task<Project?> GetByIdAsync(ProjectId id, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.FromResult(id == Project.Id ? Project : null);
    public Task AddAsync(Project project, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.CompletedTask;
    public Task<bool> ExistsByKeyAsync(ProjectKey key, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.FromResult(false);
    public Task<IReadOnlyList<Project>> GetAccessibleToTeamsAsync(IReadOnlyCollection<TeamId> teamIds, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.FromResult<IReadOnlyList<Project>>([]);
    public Task UpdateAsync(Project project, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.CompletedTask;
    public Task<IReadOnlyList<Project>> GetAccessibleToUserAsync(UserId userId, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.FromResult<IReadOnlyList<Project>>([]);
    Task<TaskItem?> ITaskItemRepository.GetByIdAsync(TaskItemId id, CancellationToken cancellationToken) => global::System.Threading.Tasks.Task.FromResult(id == Task.Id ? Task : null);
    public Task AddAsync(TaskItem taskItem, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.CompletedTask;
    public Task UpdateAsync(TaskItem taskItem, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.CompletedTask;
    public Task<IReadOnlyList<TaskItem>> GetByProjectAsync(ProjectId projectId, TaskPilot.Domain.Tasks.TaskItems.TaskStatus? status = null, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.FromResult<IReadOnlyList<TaskItem>>([]);
    public Task<decimal?> GetMaxPositionAsync(ProjectId projectId, TaskPilot.Domain.Tasks.TaskItems.TaskStatus status, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.FromResult<decimal?>(null);
    public Task<TaskItem?> GetByNumberAsync(ProjectId projectId, TaskNumber number, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.FromResult<TaskItem?>(null);
    public Task<bool> CanAccessAsync(ProjectId projectId, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.FromResult(CanAccess);
    public Task<bool> CanUserAccessAsync(ProjectId projectId, UserId userId, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.FromResult(CanAccess);
    public Task<RefinementRound?> GetByIdAsync(RefinementRoundId id, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.FromResult(Rounds.FirstOrDefault(x => x.Id == id));
    public Task AddAsync(RefinementRound round, CancellationToken cancellationToken = default) { Rounds.Add(round); return global::System.Threading.Tasks.Task.CompletedTask; }
    public Task UpdateAsync(RefinementRound round, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.CompletedTask;
    public Task RemoveAsync(RefinementRound round, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.CompletedTask;
    public Task<int> CountByTaskAsync(TaskItemId id, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.FromResult(Rounds.Count(x => x.TaskItemId == id));
    Task<IReadOnlyList<RefinementRound>> IRefinementRoundRepository.GetByTaskAsync(TaskItemId id, CancellationToken cancellationToken) => global::System.Threading.Tasks.Task.FromResult<IReadOnlyList<RefinementRound>>(Rounds.Where(x => x.TaskItemId == id).OrderBy(x => x.RoundNumber).ToList());
    public Task<RefinementRound?> GetLatestOpenByTaskAsync(TaskItemId id, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.FromResult(Rounds.LastOrDefault(x => x.TaskItemId == id && x.Outcome == RefinementOutcome.Open));
    public Task<AgentRun?> GetByIdAsync(AgentRunId id, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.FromResult(Runs.FirstOrDefault(x => x.Id == id));
    public Task AddAsync(AgentRun run, CancellationToken cancellationToken = default) { Runs.Add(run); return global::System.Threading.Tasks.Task.CompletedTask; }
    public Task UpdateAsync(AgentRun run, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.CompletedTask;
    public Task RemoveAsync(AgentRun run, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.CompletedTask;
    public Task<IReadOnlyList<AgentRun>> GetActiveByTaskAsync(TaskItemId id, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.FromResult<IReadOnlyList<AgentRun>>(Runs.Where(x => x.TaskItemId == id && x.IsActive).ToList());
    Task<IReadOnlyList<AgentRun>> IAgentRunRepository.GetByTaskAsync(TaskItemId id, CancellationToken cancellationToken) => global::System.Threading.Tasks.Task.FromResult<IReadOnlyList<AgentRun>>(Runs.Where(x => x.TaskItemId == id).OrderByDescending(x => x.QueuedAt).ToList());
    public Task<IReadOnlyList<AgentRun>> GetStaleAsync(DateTimeOffset queuedBefore, DateTimeOffset heartbeatBefore, int max, CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.FromResult<IReadOnlyList<AgentRun>>([]);
    public Task<AiProviderConfig?> GetAsync(CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.FromResult(Provider);
    public Task AddAsync(AiProviderConfig config, CancellationToken cancellationToken = default) { Provider = config; return global::System.Threading.Tasks.Task.CompletedTask; }
    public Task UpdateAsync(AiProviderConfig config, CancellationToken cancellationToken = default) { Provider = config; return global::System.Threading.Tasks.Task.CompletedTask; }
    public long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate) where TId : notnull => 1;
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.FromResult(1);
    public Task<Result> SaveChangesAsync<TId>(AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken cancellationToken = default) where TId : notnull => SaveCheckedAsync(cancellationToken);
    public Task<Result> SaveCheckedAsync(CancellationToken cancellationToken = default) => global::System.Threading.Tasks.Task.FromResult(Result.Success());
    public void DiscardChanges() { }
    public Task DispatchAsync(AgentRunId agentRunId, int attempt, CancellationToken cancellationToken = default) { Published.Add(agentRunId); return global::System.Threading.Tasks.Task.CompletedTask; }
    public void LlmCall(AgentRunId runId, int runAttempt, int callNumber, string? model, TokenUsage? usage, TimeSpan latency, string outcome) { }
    public void Information(string eventName, AgentRunId? runId = null, string? detail = null) { }
    public void Warning(string eventName, AgentRunId? runId = null, string? detail = null) { }
    public void Detail(AgentRunId runId, string kind, string text) { }
}
