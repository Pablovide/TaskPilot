using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TaskPilot.Domain;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Repositories;
using TaskPilot.Domain.Projects.Repositories.Sync;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Ai;
using TaskPilot.Infrastructure.Messaging;
using TaskPilot.Infrastructure.Persistence;
using TaskPilot.Infrastructure.Persistence.Repositories.Agents;
using TaskPilot.Infrastructure.Persistence.Repositories.Projects;
using TaskPilot.Infrastructure.Persistence.Repositories.Tasks;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Api.Tests.Infrastructure.Deliveries;

/// <summary>
/// The delivery flow with the real services, event handlers, in-process dispatcher and after-commit collector. The broker and the
/// repository host are in memory; the store is <see cref="DeliveryMemory"/>, or a real PostgreSQL when options are given. Every message
/// gets a scope of its own, as in the Worker.
/// </summary>
internal sealed class DeliveryHarness : IAsyncDisposable, IAgentDeliveryDispatcher, IRepositorySyncDispatcher, IAgentRunDispatcher
{
    public const string Branch = "tp-1-retry";

    /// <summary>What the database holds in place of the token.</summary>
    public const string Cipher = "cipher-text-of-the-token";

    public static readonly AgentDeliveryTiming Timing = new(TimeSpan.FromMinutes(14), TimeSpan.FromSeconds(30));

    private static readonly CommitSha Base = CommitSha.Create(new string('a', 40)).Value;

    private readonly ServiceProvider _services;
    private readonly Runs _runs = new();
    private readonly bool _live;

    public DeliveryHarness(bool push = true, bool linked = true, DbContextOptions<TaskPilotDbContext>? database = null, AgentDeliveryTiming? timing = null)
    {
        _live = database is not null;
        Project = Project.Create(ProjectName.Create("Delivery").Value, ProjectKey.Create("DLV").Value, null, false, Now).Value;
        if (linked)
        {
            Ok(Project.LinkRepository(
                RepositoryUrl.Create("https://github.com/org/repo.git").Value, BranchName.Create("main").Value,
                EncryptedSecret.Create(Cipher).Value, Role.Admin, [], push));
            Project.MarkSyncStarted(Project.RepositoryLink!.Id, Now);
            Project.RecordSyncSucceeded(Project.RepositoryLink.Id, Base, 1, [], Now);
        }

        Project.ClearDomainEvents();
        Task = NewTask(1);
        Tasks.Items.Add(Task);
        Memory.Put(Project);

        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Trace).AddFilter("Microsoft", LogLevel.Warning).AddProvider(Logs));
        services.AddDomain();
        services.AddAgentDeliveryWorker();
        services.AddSingleton(timing ?? Timing);
        services.AddSingleton<TimeProvider>(Waits);
        services.AddSingleton(new RepositorySyncTiming(TimeSpan.FromMinutes(7), TimeSpan.FromSeconds(2)));
        services.AddSingleton<IRepositoryWriter>(Host).AddSingleton<IPullRequestClient>(Host).AddSingleton<IDeliveryChangeBuilder>(Host);
        services.AddSingleton<IRepositoryUrlPolicy>(Host);
        services.AddSingleton<IAgentDeliveryDispatcher>(this).AddSingleton<IRepositorySyncDispatcher>(this).AddSingleton<IAgentRunDispatcher>(this);
        services.AddSingleton<IAgentRunLog>(p => new LoggerAgentRunLog(p.GetRequiredService<ILogger<LoggerAgentRunLog>>(), isDevelopment: true));
        services.AddSingleton<IAiProviderConfigRepository, NoProvider>().AddSingleton<ILlmPricing, NoPricing>();
        services.AddScoped<IDomainEventDispatcher, InProcessDomainEventDispatcher>();
        services.AddScoped<PostCommitMessages>().AddScoped<IPostCommitMessages>(p => p.GetRequiredService<PostCommitMessages>());
        if (database is not null)
        {
            services.AddScoped(_ => new TaskPilotDbContext(database)).AddScoped<EfUnitOfWork>();
            services.AddAgentsRepositories().AddProjectsRepositories().AddTasksRepositories();
            services.AddSingleton<IAiProviderConfigRepository, NoProvider>();
        }
        else
        {
            services.AddSingleton(Memory).AddScoped<DeliverySession>();
            services.AddScoped<IAgentDeliveryRepository>(p => p.GetRequiredService<DeliverySession>());
            services.AddScoped<IProjectRepository>(p => p.GetRequiredService<DeliverySession>());
            services.AddScoped<IActivityEntryRepository>(p => p.GetRequiredService<DeliverySession>());
            services.AddSingleton<ITaskItemRepository>(Tasks).AddSingleton<IAgentRunRepository>(_runs);
        }

        services.AddScoped<IOptimisticUnitOfWork>(p => new PostCommitUnitOfWork(
            database is null ? p.GetRequiredService<DeliverySession>() : p.GetRequiredService<EfUnitOfWork>(),
            p.GetRequiredService<PostCommitMessages>()));
        _services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    /// <summary>Every reading of the clock is a second later than the last one.</summary>
    public DateTimeOffset Now { get; set; } = new(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);

    /// <summary>Whoever reports the task and hands it over.</summary>
    public User Person { get; } = User.CreateInitialAdmin(
        Email.Create("person@example.com").Value, DisplayName.Create("Person").Value, PasswordHash.Create("not-a-hash").Value, false,
        new DateTimeOffset(2026, 12, 27, 9, 0, 0, TimeSpan.Zero)).Value;

    public DeliveryMemory Memory { get; } = new();

    public FakeGitHost Host { get; } = new();

    public TaskStore Tasks { get; } = new();

    public RecordedLogs Logs { get; } = new();

    public Project Project { get; }

    public TaskItem Task { get; }

    /// <summary>The delivery messages on the broker, oldest first.</summary>
    public Queue<DeliverAgentRun> Messages { get; } = new();

    public List<SyncRepository> Syncs { get; } = [];

    public bool BrokerIsDown { get; set; }

    /// <summary>The waits of the flow; each one is over at once.</summary>
    public SkippedWaits Waits { get; } = new();

    public AgentDelivery Delivery => Assert.Single(Memory.Deliveries);

    /// <summary>The stored link, as the next scope will read it.</summary>
    public RepositoryLink Link => Memory.Read<Project>(Project.Id)!.Value.Row.RepositoryLink!;

    public IEnumerable<ActivityEntry> DeliveryActivity => Memory.Activity.Where(
        e => e.Type is ActivityType.AgentChangesDelivered or ActivityType.AgentDeliveryFailed);

    public static void Ok(Result result) => Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);

    public DateTimeOffset Tick() => Now = Now.AddSeconds(1);

    public TaskItem NewTask(int number)
    {
        var task = TaskItem.Create(Project.Id, TaskNumber.Create(number).Value, "Add retry", null, Actor.Human(Person.Id), number, Now).Value;
        var human = task.Reporter;
        Ok(task.PromoteManually(Score.Create(3).Value, human, Now));
        Ok(task.Assign(human, human, Now));
        Ok(task.Reassign(Actor.Agent(), human, null, "Do it.", BranchName.Create(Branch).Value, Now));
        Ok(task.StartDoing(Actor.Agent(), Now));
        task.ClearDomainEvents();
        return task;
    }

    /// <summary>A pipeline run of <paramref name="task"/> that has passed every stage and is still Running.</summary>
    public AgentRun NewRun(TaskItem? task = null, PipelineProfile profile = PipelineProfile.Minimal)
    {
        var run = AgentRun.Queue(
            (task ?? Task).Id, AgentRunKind.Pipeline, 100_000, RunLimits.Create(profile: profile).Value, Actor.Human(Person.Id), Now).Value;
        Ok(run.Start(Now));
        Ok(run.RecordBase(Base.Value, BranchName.Create(Branch).Value));
        Ok(run.AddUsage(TokenUsage.Create(10, 5).Value, "test-model", Now));
        PipelineStage[] stages = profile == PipelineProfile.Full
            ? [PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer, PipelineStage.Reviewer, PipelineStage.Tester]
            : [PipelineStage.Planner, PipelineStage.Implementer, PipelineStage.Reviewer];
        foreach (var stage in stages)
        {
            Ok(run.RecordStage(stage, "{}", StageOutcome.Pass, ReviewFindingKinds.None, TokenUsage.Zero, Now));
        }

        run.ClearDomainEvents();
        return run;
    }

    public ChangeProposal NewProposal() => ChangeProposal.Create(
        "Plan", string.Empty, "diff", ChangeProposal.TestsNotExecuted, "[]", Base.Value, BranchName.Create(Branch).Value, Now).Value;

    /// <summary>Applies <paramref name="end"/> to the run and saves, with every handler of its events, as the executor does.</summary>
    public async Task EndRunAsync(AgentRun run, Func<AgentRun, Result> end)
    {
        await using var scope = _services.CreateAsyncScope();
        if (_live)
        {
            run = (await scope.ServiceProvider.GetRequiredService<IAgentRunRepository>().GetByIdAsync(run.Id))!;
            Ok(end(run));
        }
        else
        {
            _runs.Items.Add(run);
            Ok(end(run));
            await scope.ServiceProvider.GetRequiredService<IDomainEventDispatcher>().DispatchAsync([.. run.DomainEvents]);
            run.ClearDomainEvents();
        }

        Ok(await scope.ServiceProvider.GetRequiredService<IOptimisticUnitOfWork>().SaveCheckedAsync());
    }

    public async Task<AgentRun> SucceedRunAsync(TaskItem? task = null, PipelineProfile profile = PipelineProfile.Minimal)
    {
        var run = NewRun(task, profile);
        await EndRunAsync(run, r => r.Succeed(NewProposal(), Now));
        return run;
    }

    public async Task<AgentDeliveryHandling> HandleAsync(DeliverAgentRun message, CancellationToken cancellationToken = default)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AgentDeliveryService>().DeliverAsync(message, Tick, cancellationToken);
    }

    /// <summary>Handles messages until the queue is empty. A worker that dies leaves its message, which comes back first.</summary>
    public async Task RunQueueAsync()
    {
        while (Messages.TryPeek(out var message))
        {
            try
            {
                await HandleAsync(message);
            }
            catch (WorkerDiedException)
            {
                continue;
            }

            Assert.Equal(message, Messages.Dequeue());
        }
    }

    public async Task<AgentDeliverySweepResult> SweepAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AgentDeliverySweep>().SweepAsync(Tick, CancellationToken.None);
    }

    /// <summary>What another process does to the project: a committed write of its own.</summary>
    public void ChangeProject(Action<Project> change)
    {
        var project = Memory.Read<Project>(Project.Id)!.Value.Row;
        change(project);
        Memory.Put(project);
    }

    public void ChangeDelivery(Action<AgentDelivery> change)
    {
        var delivery = Delivery;
        change(delivery);
        Memory.Put(delivery);
    }

    /// <summary>A retry by a person, as <c>RetryAgentRunDeliveryService</c> saves it.</summary>
    public void RetryByHand()
    {
        ChangeDelivery(d => Ok(d.Retry(Tick(), Timing.StaleAfter)));
        Messages.Enqueue(new DeliverAgentRun(Delivery.Id, Delivery.Attempt));
    }

    public System.Threading.Tasks.Task DispatchAsync(DeliverAgentRun message, CancellationToken cancellationToken = default)
    {
        ThrowIfDown();
        Messages.Enqueue(message);
        return System.Threading.Tasks.Task.CompletedTask;
    }

    public System.Threading.Tasks.Task DispatchAsync(SyncRepository message, CancellationToken cancellationToken = default)
    {
        ThrowIfDown();
        Syncs.Add(message);
        return System.Threading.Tasks.Task.CompletedTask;
    }

    public System.Threading.Tasks.Task DispatchAsync(DeleteRepositoryClone message, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public System.Threading.Tasks.Task DispatchAsync(AgentRunId agentRunId, int attempt, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    private void ThrowIfDown()
    {
        if (BrokerIsDown)
        {
            throw new InvalidOperationException("The broker is down.");
        }
    }

    internal sealed class TaskStore : ITaskItemRepository
    {
        public List<TaskItem> Items { get; } = [];

        public Task<TaskItem?> GetByIdAsync(TaskItemId id, CancellationToken cancellationToken = default) =>
            System.Threading.Tasks.Task.FromResult(Items.Find(t => t.Id == id));

        public Task UpdateAsync(TaskItem taskItem, CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.CompletedTask;

        public Task AddAsync(TaskItem taskItem, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<TaskItem>> GetByProjectAsync(
            ProjectId projectId, TaskStatus? status = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<decimal?> GetMaxPositionAsync(ProjectId projectId, TaskStatus status, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<TaskItem?> GetByNumberAsync(ProjectId projectId, TaskNumber number, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class Runs : IAgentRunRepository
    {
        public List<AgentRun> Items { get; } = [];

        public Task<AgentRun?> GetByIdAsync(AgentRunId id, CancellationToken cancellationToken = default) =>
            System.Threading.Tasks.Task.FromResult(Items.Find(r => r.Id == id));

        public Task AddAsync(AgentRun run, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task UpdateAsync(AgentRun run, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task RemoveAsync(AgentRun run, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<AgentRun>> GetActiveByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<AgentRun>> GetByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<AgentRun>> GetStaleAsync(
            DateTimeOffset queuedBefore, DateTimeOffset heartbeatBefore, int max, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    internal sealed class SkippedWaits : TimeProvider
    {
        public List<TimeSpan> Asked { get; } = [];

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Asked.Add(dueTime);
            return base.CreateTimer(callback, state, TimeSpan.Zero, period);
        }
    }

    private sealed class NoProvider : IAiProviderConfigRepository
    {
        public Task<AiProviderConfig?> GetAsync(CancellationToken cancellationToken = default) =>
            System.Threading.Tasks.Task.FromResult<AiProviderConfig?>(null);

        public Task AddAsync(AiProviderConfig config, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task UpdateAsync(AiProviderConfig config, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class NoPricing : ILlmPricing
    {
        public decimal? EstimateCostUsd(ProviderKind kind, string model, TokenUsage usage) => null;
    }

    /// <summary>Every log line with its exception, whatever the level.</summary>
    internal sealed class RecordedLogs : ILoggerProvider
    {
        public ConcurrentQueue<string> Lines { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Recorder(Lines);

        public void Dispose()
        {
        }

        private sealed class Recorder(ConcurrentQueue<string> lines) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                lines.Enqueue($"{formatter(state, exception)} {exception}");
        }
    }
}
