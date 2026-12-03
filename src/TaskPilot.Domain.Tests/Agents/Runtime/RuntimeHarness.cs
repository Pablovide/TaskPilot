using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Agents.Providers;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;
using TaskPilot.Domain.Tests.Tasks.TaskItems;

namespace TaskPilot.Domain.Tests.Agents.Runtime;

/// <summary>
/// Wires an <see cref="AgentRunExecutor"/> over in-memory fakes: one shared run store, a scoped unit of work per scope (handler
/// effects are committed only by the executor's scope), a manual clock, a scripted model and a recording log.
/// </summary>
internal sealed class RuntimeHarness
{
    public static readonly DateTimeOffset Start = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

    public static readonly LlmOutputSchema Schema = LlmOutputSchema.Create("{\"type\":\"object\"}", typeof(TestOutput)).Value;

    public static readonly PromptTemplateId Template = PromptTemplateId.Create("test", 1);

    public RuntimeHarness()
    {
        Client = new ScriptedLlmClient(Store);
        Runs = new FakeAgentRunRepository(Store, new RunTracking());
        Prompts = new PromptBuilder(Templates, Tokens);
        Services = new TestServices()
            .Singleton<IAgentRunDispatcher>(Dispatcher)
            .Scoped(_ => new EffectSink())
            .Scoped(_ => new RunTracking())
            .Scoped<IAgentRunRepository>(scope => new FakeAgentRunRepository(Store, (RunTracking)scope.GetService(typeof(RunTracking))!))
            .Scoped<IOptimisticUnitOfWork>(scope => new TestUnitOfWork(
                Store, (EffectSink)scope.GetService(typeof(EffectSink))!, (RunTracking)scope.GetService(typeof(RunTracking))!));
        Task = TaskTestData.NewTask();
        Tasks.Items.Add(Task);
        Providers.Stored = Ollama();
    }

    public RuntimeStore Store { get; } = new();

    public ManualTimeProvider Clock { get; } = new(Start);

    public ScriptedLlmClient Client { get; }

    public RecordingRuntimeLog Log { get; } = new();

    public FakeAiProviderRepository Providers { get; } = new();

    public FakeTaskItemRepository Tasks { get; } = new();

    /// <summary>A repository outside any execution scope (the sweep's batch read).</summary>
    public FakeAgentRunRepository Runs { get; }

    public FakeAgentRunDispatcher Dispatcher { get; } = new();

    public FakeTemplateStore Templates { get; } = new();

    public CharacterTokenEstimator Tokens { get; } = new();

    public PromptBuilder Prompts { get; }

    public TestServices Services { get; }

    public AgentRuntimeOptions Options { get; set; } = AgentRuntimeOptions.Default;

    public TaskItem Task { get; }

    public UserId Requester { get; } = UserId.New();

    /// <summary>The effect sink of the scope the last executor was created in (what a handler stages).</summary>
    public EffectSink CurrentEffects { get; private set; } = new();

    public AgentRunExecutor? LastExecutor { get; private set; }

    public DateTimeOffset Now() => Clock.GetUtcNow();

    public static AiProviderConfig Ollama() => AiProviderConfig.Configure(
        ProviderKind.Ollama, "qwen2.5:3b", new Uri("http://ollama:11434"), null, 100_000, UserId.New(), Role.Admin, Start).Value;

    public AgentRun Queue(AgentRunKind kind = AgentRunKind.Analyst, int budget = 100_000, RunLimits? limits = null) =>
        Store.Add(AgentRun.Queue(Task.Id, kind, budget, limits ?? RunLimits.Default, Actor.Human(Requester), Now()).Value);

    public AgentRun Running(AgentRunKind kind = AgentRunKind.Analyst, int budget = 100_000, RunLimits? limits = null)
    {
        var run = Queue(kind, budget, limits);
        Assert.True(run.Start(Now()).IsSuccess);
        run.ClearDomainEvents();
        return run;
    }

    public TestHandler Handle(Func<AgentRunContext, CancellationToken, Task<AgentRunOutcome>> body, AgentRunKind kind = AgentRunKind.Analyst)
    {
        var handler = new TestHandler(kind, body);
        Services.Handlers.Add(handler);
        return handler;
    }

    public PromptPlan Plan(int maxOutputTokens = 100, string task = "Fix the login form") => Prompts.CreatePlan(
        Template,
        [new PromptSection(PromptSectionNames.Task, task, 500, null, true)],
        Schema,
        maxOutputTokens,
        0.2f);

    public AgentRunExecutor NewExecutor()
    {
        var scope = (TestScope)Services.CreateScope();
        CurrentEffects = (EffectSink)scope.GetService(typeof(EffectSink))!;
        LastExecutor = new AgentRunExecutor(
            Services,
            (IAgentRunRepository)scope.GetService(typeof(IAgentRunRepository))!,
            Tasks,
            Providers,
            (IOptimisticUnitOfWork)scope.GetService(typeof(IOptimisticUnitOfWork))!,
            new ScriptedClientFactory(Client),
            Services.Handlers,
            Prompts,
            Tokens,
            Log,
            Options,
            AgentRunSweepOptions.Default,
            Clock);
        return LastExecutor;
    }

    public Task<AgentRunExecutionResult> ExecuteAsync(
        AgentRun run, int? messageAttempt = null, int? ownedAttempt = null, CancellationToken stoppingToken = default) =>
        NewExecutor().ExecuteAsync(new RunAgentRun(run.Id, messageAttempt ?? run.Attempt), Now, ownedAttempt, stoppingToken);

    public StructuredCallHelper Helper(List<TimeSpan>? delays = null, Func<CancellationToken, Task>? beforeCall = null) => new(
        Client,
        Prompts,
        Tokens,
        Log,
        Options,
        Clock,
        new StructuredCallHooks(
            Now,
            (_, _) =>
            {
                Store.Note("commit");
                Interlocked.Increment(ref Store.Commits);
                return System.Threading.Tasks.Task.CompletedTask;
            },
            beforeCall ?? (_ => System.Threading.Tasks.Task.CompletedTask),
            (delay, _) =>
            {
                delays?.Add(delay);
                return System.Threading.Tasks.Task.CompletedTask;
            }));
}

internal sealed class TestHandler(AgentRunKind kind, Func<AgentRunContext, CancellationToken, Task<AgentRunOutcome>> body) : IAgentRunHandler
{
    private int _executions;

    public AgentRunKind Kind => kind;

    public int Executions => _executions;

    public AgentRunContext? Context { get; private set; }

    public Task<AgentRunOutcome> ExecuteAsync(AgentRunContext context, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _executions);
        Context = context;
        return body(context, cancellationToken);
    }
}

/// <summary>Effects scripted per test: each application runs <c>body</c> on the fresh context and is counted.</summary>
internal sealed class TestEffects(Func<AgentRunApplyContext, int, AgentRunOutcome> body) : IAgentRunEffects
{
    private int _applications;

    public int Applications => _applications;

    public List<AgentRunApplyContext> Contexts { get; } = [];

    public Task<AgentRunOutcome> ApplyAsync(AgentRunApplyContext context, CancellationToken cancellationToken)
    {
        var application = Interlocked.Increment(ref _applications);
        Contexts.Add(context);
        return Task.FromResult(body(context, application));
    }
}
