using System.Text.Json;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Llm.Schemas;
using TaskPilot.Domain.Agents.Memory;
using TaskPilot.Domain.Agents.Pipeline;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Agents.Analyst;
using TaskPilot.Domain.Tests.Agents.Providers;
using TaskPilot.Domain.Tests.Agents.Runtime;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;

namespace TaskPilot.Domain.Tests.Agents.Pipeline;

/// <summary>
/// One pipeline run through the REAL executor, session (stage recorder), structured-call helper, prompt builder and embedded
/// templates, over in-memory fakes: project TP with a synced repository, task TP-12 in ToDo handed to the agent with an
/// instruction and the working branch <c>tp-12-readme</c>, a clone with <c>README</c> = "Hello World!\n", a scripted model per
/// stage, a fake file reader, memory provider and repository-context provider.
/// </summary>
internal sealed class PipelineHarness
{
    public const string DefaultCommit = "1111111111111111111111111111111111111111";

    public const string WorkingBranchCommit = "2222222222222222222222222222222222222222";

    public const string WorkingBranch = "tp-12-readme";

    public const string Instruction = "Change the README greeting to Hello TaskPilot!";

    public PipelineHarness(string title = "Update the README greeting", string description = "The README should greet TaskPilot users.")
    {
        Client = new PipelineLlmClient(Store);
        Prompts = new PromptBuilder(new EmbeddedPromptTemplateStore([new PromptTemplateAssembly(typeof(PipelineRunHandler).Assembly)]), Tokens);
        Services = new TestServices()
            .Scoped(_ => new EffectSink())
            .Scoped(_ => new RunTracking())
            .Scoped<IAgentRunRepository>(scope => new FakeAgentRunRepository(Store, (RunTracking)scope.GetService(typeof(RunTracking))!))
            .Scoped<IOptimisticUnitOfWork>(scope => new TestUnitOfWork(
                Store, (EffectSink)scope.GetService(typeof(EffectSink))!, (RunTracking)scope.GetService(typeof(RunTracking))!));

        Project = Project.Create(ProjectName.Create("TaskPilot").Value, ProjectKey.Create("TP").Value, "desc", false, RuntimeHarness.Start).Value;
        LinkSyncedRepository();
        Projects.Items.Add(Project);

        Task = TaskItem.Create(Project.Id, TaskNumber.Create(12).Value, title, description, Actor.Human(Delegator), 1m, RuntimeHarness.Start).Value;
        Ok(Task.PromoteManually(Score.Create(3).Value, Actor.Human(Delegator), RuntimeHarness.Start));
        Ok(Task.Assign(Actor.Human(Delegator), Actor.Human(Delegator), RuntimeHarness.Start));
        Ok(Task.Reassign(Actor.Agent(), Actor.Human(Delegator), "Please take this one.", Instruction, BranchName.Create(WorkingBranch).Value, RuntimeHarness.Start));
        Task.ClearDomainEvents();
        Tasks.Items.Add(Task);

        Files.Files["README"] = new RepositoryFileState("README", FileStatus.Present, "Hello World!\n");
        Providers.Stored = RuntimeHarness.Ollama();
    }

    public UserId Delegator { get; } = UserId.New();

    public RuntimeStore Store { get; } = new();

    public ManualTimeProvider Clock { get; } = new(RuntimeHarness.Start);

    public PipelineLlmClient Client { get; }

    public RecordingRuntimeLog Log { get; } = new();

    public FakeAiProviderRepository Providers { get; } = new();

    public FakeTaskItemRepository Tasks { get; } = new();

    public FakeProjectRepository Projects { get; } = new();

    public FakeRepositoryContextProvider Repository { get; } = new();

    public FakeRepositoryFileReader Files { get; } = new();

    public FakeTaskMemoryProvider Memory { get; } = new();

    public CharacterTokenEstimator Tokens { get; } = new();

    public PromptBuilder Prompts { get; }

    public TestServices Services { get; }

    public PipelineOptions Options { get; set; } = PipelineOptions.Default;

    public AgentRuntimeOptions RuntimeOptions { get; set; } = AgentRuntimeOptions.Default;

    public Project Project { get; }

    public TaskItem Task { get; }

    /// <summary>The host stop token of the next execution.</summary>
    public CancellationTokenSource Stop { get; private set; } = new();

    public DateTimeOffset Now() => Clock.GetUtcNow();

    public static void Ok(Result result) => Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);

    public AgentRun Queue(int budget = 100_000, PipelineProfile profile = PipelineProfile.Minimal) =>
        Store.Add(AgentRun.Queue(
            Task.Id, AgentRunKind.Pipeline, budget, RunLimits.Create(profile: profile).Value, Actor.Human(Delegator), Now()).Value);

    public AgentRun Row(AgentRun run) => Store.Runs[run.Id];

    public PipelineRunHandler Handler() => new(Projects, Repository, Files, Memory, Options, RuntimeOptions, Log);

    public Task<AgentRunExecutionResult> ExecuteAsync(AgentRun run, int? messageAttempt = null, int? ownedAttempt = null)
    {
        Stop = new CancellationTokenSource();
        var scope = (TestScope)Services.CreateScope();
        var executor = new AgentRunExecutor(
            Services,
            (IAgentRunRepository)scope.GetService(typeof(IAgentRunRepository))!,
            Tasks,
            Providers,
            (IOptimisticUnitOfWork)scope.GetService(typeof(IOptimisticUnitOfWork))!,
            new ScriptedClientFactory(Client),
            [Handler()],
            Prompts,
            Tokens,
            Log,
            RuntimeOptions,
            AgentRunSweepOptions.Default,
            Clock);
        return executor.ExecuteAsync(new RunAgentRun(run.Id, messageAttempt ?? run.Attempt), Now, ownedAttempt, Stop.Token);
    }

    public Task<AgentRunExecutionResult> RunAsync(int budget = 100_000) => ExecuteAsync(Queue(budget));

    private void LinkSyncedRepository()
    {
        Ok(Project.LinkRepository(
            RepositoryUrl.Create("https://github.com/octocat/Hello-World.git").Value, BranchName.Create("main").Value, null, Role.Admin, []));
        var link = Project.RepositoryLink!;
        Project.MarkSyncQueued(link.Id, RuntimeHarness.Start);
        Project.MarkSyncStarted(link.Id, RuntimeHarness.Start);
        var sha = CommitSha.Create(DefaultCommit).Value;
        Project.RecordSyncSucceeded(link.Id, sha, 1, [new RepositoryBranch(link.DefaultBranch, sha, RuntimeHarness.Start)], RuntimeHarness.Start);
        Project.ClearDomainEvents();
    }

    // Scripted outputs.
    public static PlannerOutput Plan(string? missingContext = null, IReadOnlyList<string>? filesToChange = null) => new(
        "Replace the greeting in the README.",
        missingContext is null ? ["Change the greeting line of README."] : [],
        [],
        filesToChange ?? (missingContext is null ? ["README"] : []),
        missingContext);

    public static ImplementerOutput Edit(string search = "Hello World!", string replace = "Hello TaskPilot!") =>
        new([new ProposedEdit("README", EditKind.Modify, search, replace, null)], "Changed the greeting.", null);

    public static ImplementerOutput AskImplementer(string question) => new([], string.Empty, question);

    public static ReviewerOutput Pass() => new(StageOutcome.Pass, ReviewFindingKinds.None, "The diff does what the task asks.", []);

    public static ReviewerOutput Bounce(string note = "Keep the exclamation mark and add a trailing period comment.") =>
        new(StageOutcome.Bounce, ReviewFindingKinds.Other, "One detail is missing.", [new ReviewComment("README", note)]);

    public static ArchitectOutput Design(string notes = "Keep the greeting on the first line of README.") => new(notes);

    public static TesterOutput Validated(string summary = "Read README: the greeting names TaskPilot.") => new(StageOutcome.Pass, summary);

    public static TesterOutput TestBounce(string summary = "README: the greeting has no final period, expected one.") =>
        new(StageOutcome.Bounce, summary);

    public static string ExpectedDiff(string replace = "Hello TaskPilot!") =>
        "diff --git a/README b/README\n--- a/README\n+++ b/README\n@@ -1 +1 @@\n-Hello World!\n+" + replace + "\n";
}

/// <summary>
/// A provider client scripted per stage (the stage is the requested output type): each call takes the next step of its stage, the
/// last step repeats. Every request is recorded per stage.
/// </summary>
internal sealed class PipelineLlmClient(RuntimeStore store) : ILlmClient
{
    private readonly Dictionary<Type, Queue<Step>> _steps = [];
    private readonly Dictionary<Type, Step> _last = [];

    public List<(Type Stage, LlmRequest Request)> Requests { get; } = [];

    public TokenUsage Usage { get; set; } = TokenUsage.Create(100, 50).Value;

    public PipelineLlmClient Then<T>(T output, TokenUsage? usage = null, Func<CancellationToken, Task>? before = null)
        where T : class
    {
        if (!_steps.TryGetValue(typeof(T), out var queue))
        {
            _steps[typeof(T)] = queue = new Queue<Step>();
        }

        queue.Enqueue(new Step(output, usage, before));
        return this;
    }

    /// <summary>Scripts outputs of any stages in run order.</summary>
    public PipelineLlmClient Script(params object[] outputs)
    {
        foreach (var output in outputs)
        {
            if (!_steps.TryGetValue(output.GetType(), out var queue))
            {
                _steps[output.GetType()] = queue = new Queue<Step>();
            }

            queue.Enqueue(new Step(output, null, null));
        }

        return this;
    }

    public List<LlmRequest> RequestsOf<T>() => [.. Requests.Where(r => r.Stage == typeof(T)).Select(r => r.Request)];

    public async Task<LlmResult<T>> CompleteAsync<T>(LlmRequest request, CancellationToken cancellationToken)
    {
        Requests.Add((typeof(T), request));
        store.Note("call:" + typeof(T).Name);
        var step = _steps.TryGetValue(typeof(T), out var queue) && queue.Count > 0
            ? queue.Dequeue()
            : _last.TryGetValue(typeof(T), out var last) ? last : throw new InvalidOperationException($"No scripted {typeof(T).Name}.");
        _last[typeof(T)] = step;
        if (step.Before is { } before)
        {
            await before(cancellationToken);
        }

        var value = (T)step.Output;
        return LlmResult.Success(new LlmCompletion<T>(value, JsonSerializer.Serialize(value, LlmJson.Options), step.Usage ?? Usage, "test-model"));
    }

    private sealed record Step(object Output, TokenUsage? Usage, Func<CancellationToken, Task>? Before);
}

/// <summary>Scripted <see cref="IRepositoryFileReader"/>: <see cref="Files"/> by path (absent = Missing); records every call.</summary>
internal sealed class FakeRepositoryFileReader : IRepositoryFileReader
{
    public Dictionary<string, RepositoryFileState> Files { get; } = new(StringComparer.Ordinal);

    /// <summary>Branches the clone has, with their head commit (the default branch "main" is always there).</summary>
    public Dictionary<string, string> Branches { get; } = new(StringComparer.Ordinal);

    public DomainError? BaseFailure { get; set; }

    public List<BranchName?> BaseRequests { get; } = [];

    public List<(string Commit, IReadOnlyList<string> Paths)> Reads { get; } = [];

    public Task<Result<RepositoryBase>> ResolveBaseAsync(ProjectId project, BranchName? workingBranch, CancellationToken cancellationToken)
    {
        BaseRequests.Add(workingBranch);
        if (BaseFailure is { } failure)
        {
            return System.Threading.Tasks.Task.FromResult(Result.Failure<RepositoryBase>(failure));
        }

        var result = workingBranch is not null && Branches.TryGetValue(workingBranch.Value, out var head)
            ? new RepositoryBase(head, workingBranch.Value, "main")
            : new RepositoryBase(PipelineHarness.DefaultCommit, "main", "main");
        return System.Threading.Tasks.Task.FromResult(Result.Success(result));
    }

    public Task<Result<IReadOnlyList<RepositoryFileState>>> ReadAsync(
        ProjectId project, string commit, IReadOnlyList<string> paths, int maxBytesPerFile, CancellationToken cancellationToken)
    {
        Reads.Add((commit, paths));
        IReadOnlyList<RepositoryFileState> states =
            [.. paths.Select(p => Files.TryGetValue(p, out var state) ? state : new RepositoryFileState(p, FileStatus.Missing, null))];
        return System.Threading.Tasks.Task.FromResult(Result.Success(states));
    }
}

/// <summary>Scripted <see cref="ITaskMemoryProvider"/> (WS1 owns the real one): <see cref="Text"/> null means no memory.</summary>
internal sealed class FakeTaskMemoryProvider : ITaskMemoryProvider
{
    public string? Text { get; set; }

    public List<int> Budgets { get; } = [];

    public PromptSection? Build(TaskItem task, int tokenBudget)
    {
        Budgets.Add(tokenBudget);

        // Deliberately "wrong" flags: the handler must pin the section as untrusted memory.
        return Text is null ? null : new PromptSection("memory", Text, tokenBudget, null, IsUntrusted: false);
    }

    public int BudgetFor(int callBudget) => (int)Math.Floor(callBudget * AgentRuntimeOptions.DefaultMemoryShare);
}
