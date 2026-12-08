using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Agents.Providers;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;

namespace TaskPilot.Domain.Tests.Agents.Runs;

internal sealed class AgentApiServiceFixture
{
    public static readonly DateTimeOffset Now = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
    public readonly UserId User = UserId.New();
    public readonly FakeProjectRepository Projects = new();
    public readonly FakeTaskItemRepository Tasks = new();
    public readonly FakeProjectAccessService Access = new();
    public readonly FakeRefinementRoundRepository Rounds = new();
    public readonly FakeAgentRunRepository Runs = new();
    public readonly FakeAiProviderRepository Providers = new();
    public readonly FakeAgentApiUnitOfWork Uow = new();
    public readonly FakeAgentDispatcher Dispatcher;
    public readonly FakeAgentRunLog Log = new();
    public readonly Project Project;
    public readonly TaskItem Task;
    public readonly ProjectAccessGuard Guard;
    public readonly AnalystOptions Options = AnalystOptions.Default;
    public readonly AnalystRunQueuer Queuer;
    public readonly AgentRunCommands RunCommands;
    public readonly AgentRunQueries RunQueries;
    public readonly RefinementCommands RefinementCommands;
    public readonly RefinementQueries RefinementQueries;

    public AgentApiServiceFixture()
    {
        Project = Project.Create(ProjectName.Create("Alpha").Value, ProjectKey.Create("ALP").Value, null, false, Now).Value;
        Projects.Items.Add(Project);
        Task = TaskItem.Create(Project.Id, TaskNumber.Create(1).Value, "Fix login", "Details", Actor.Human(User), 1m, Now).Value;
        Tasks.Items.Add(Task);
        Guard = new ProjectAccessGuard(Projects, Tasks, Access);
        ConfigureProvider();
        Dispatcher = new FakeAgentDispatcher(Uow);
        Queuer = new AnalystRunQueuer(Guard, Rounds, Runs, Providers, Uow, Dispatcher, Log, Options);
        RunQueries = new AgentRunQueries(Guard, Runs, Uow);
        RunCommands = new AgentRunCommands(Queuer, RunQueries);
        RefinementCommands = new RefinementCommands(Guard, Rounds, Tasks, Uow, Queuer);
        RefinementQueries = new RefinementQueries(Guard, Rounds, Runs, Providers, Options);
    }

    public void ConfigureProvider()
    {
        Providers.Stored = AiProviderConfig.Configure(ProviderKind.Ollama, "test", new Uri("http://localhost:11434"), null,
            4096, User, Role.Admin, Now).Value;
    }

    public RefinementRound AddRound(int number, int questions = 1, bool answered = false, RefinementOutcome outcome = RefinementOutcome.Open)
    {
        var drafts = Enumerable.Range(0, questions).Select(i => new QuestionDraft($"Question {i}", CommentId.New())).ToList();
        var round = RefinementRound.Create(Task.Id, number - 1, 3, number - 1, AnalystOptions.DefaultMaxManualRounds, false, Score.Create(5).Value, drafts, "Rationale.", AgentRunId.New(), Now).Value;
        Rounds.Items.Add(round);
        if (answered) foreach (var q in round.Questions) Assert.True(round.AnswerQuestion(q.Id, CommentId.New(), Now).IsSuccess);
        if (outcome != RefinementOutcome.Open) Assert.True(round.Evaluate(outcome, Score.Create(5).Value, "Evaluated.", AgentRunId.New(), Now).IsSuccess);
        return round;
    }

    public AgentRun AddActiveRun()
    {
        var run = AgentRun.Queue(Task.Id, AgentRunKind.Analyst, 4096, RunLimits.Default, Actor.Human(User), Now).Value;
        Runs.Items.Add(run);
        return run;
    }
}

/// <summary>In-memory runs for the API services; <c>UpdateAsync</c> refuses a run not handed out by a tracked read (R1-06).</summary>
internal sealed class FakeAgentRunRepository : IAgentRunRepository
{
    private readonly HashSet<AgentRun> _tracked = new(ReferenceEqualityComparer.Instance);
    public List<AgentRun> Items { get; } = [];
    public Task<AgentRun?> GetByIdAsync(AgentRunId id, CancellationToken cancellationToken = default) => Task.FromResult(Track(Items.FirstOrDefault(x => x.Id == id)));
    public Task AddAsync(AgentRun run, CancellationToken cancellationToken = default) { Items.Add(run); Track(run); return Task.CompletedTask; }
    public Task UpdateAsync(AgentRun run, CancellationToken cancellationToken = default) { TrackedGuard.ThrowIfNotHandedOut(_tracked, run); return Task.CompletedTask; }
    public Task RemoveAsync(AgentRun run, CancellationToken cancellationToken = default) { Items.Remove(run); return Task.CompletedTask; }
    public Task<IReadOnlyList<AgentRun>> GetActiveByTaskAsync(TaskItemId id, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AgentRun>>(Items.Where(x => x.TaskItemId == id && x.IsActive).Select(x => Track(x)!).ToList());
    public Task<IReadOnlyList<AgentRun>> GetByTaskAsync(TaskItemId id, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AgentRun>>(Items.Where(x => x.TaskItemId == id).OrderByDescending(x => x.QueuedAt).ToList());
    public Task<IReadOnlyList<AgentRun>> GetStaleAsync(DateTimeOffset queuedBefore, DateTimeOffset heartbeatBefore, int max, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AgentRun>>([]);
    private AgentRun? Track(AgentRun? run) { if (run is not null) _tracked.Add(run); return run; }
}

internal sealed class FakeAgentApiUnitOfWork : IOptimisticUnitOfWork
{
    public int Saves { get; private set; }
    public DomainError? NextError { get; set; }
    public DomainError? AlwaysError { get; set; }
    public long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate) where TId : notnull => 1;
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(1);
    public Task<Result> SaveChangesAsync<TId>(AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken cancellationToken = default) where TId : notnull => SaveCheckedAsync(cancellationToken);
    public Task<Result> SaveCheckedAsync(CancellationToken cancellationToken = default) { Saves++; var error = NextError ?? AlwaysError; NextError = null; return Task.FromResult(error is null ? Result.Success() : Result.Failure(error)); }
    public void DiscardChanges() { }
}

internal sealed class FakeAgentDispatcher(FakeAgentApiUnitOfWork uow) : IAgentRunDispatcher
{
    public bool Fail { get; set; }
    public List<(AgentRunId Id, int Attempt)> Published { get; } = [];
    public Task DispatchAsync(AgentRunId agentRunId, int attempt, CancellationToken cancellationToken = default)
    {
        if (uow.Saves == 0) throw new InvalidOperationException("Not committed.");
        if (Fail) throw new InvalidOperationException("not exposed");
        Published.Add((agentRunId, attempt));
        return Task.CompletedTask;
    }
}

internal sealed class FakeAgentRunLog : IAgentRunLog
{
    public List<string> Warnings { get; } = [];
    public void LlmCall(AgentRunId runId, int runAttempt, int callNumber, string? model, TokenUsage? usage, TimeSpan latency, string outcome) { }
    public void Information(string eventName, AgentRunId? runId = null, string? detail = null) { }
    public void Warning(string eventName, AgentRunId? runId = null, string? detail = null) => Warnings.Add(eventName);
    public void Detail(AgentRunId runId, string kind, string text) { }
}
