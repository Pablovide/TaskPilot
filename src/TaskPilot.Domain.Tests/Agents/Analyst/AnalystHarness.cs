using TaskPilot.Domain.Agents.Analyst;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Tasks.Activity;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;

namespace TaskPilot.Domain.Tests.Agents.Analyst;

/// <summary>
/// One analyst run over in-memory fakes: a project "TP", task TP-7 in Backlog, a Running Analyst run with a 10 000-token
/// budget, a fixed clock, and scripted helper / repository-context provider.
/// </summary>
internal sealed class AnalystHarness
{
    public static readonly DateTimeOffset Created = new(2026, 3, 2, 9, 0, 0, TimeSpan.Zero);

    public static readonly DateTimeOffset Now = new(2026, 3, 2, 10, 0, 0, TimeSpan.Zero);

    public const string Rationale = "Small change in one module.";

    public AnalystHarness(string title = "Export invoices as CSV", string description = "Users want a CSV export of their invoices.")
    {
        Project = Project.Create(ProjectName.Create("TaskPilot").Value, ProjectKey.Create("TP").Value, "desc", false, Created).Value;
        Task = TaskItem.Create(Project.Id, TaskNumber.Create(7).Value, title, description, Actor.Human(Reporter), 1m, Created).Value;
        Task.ClearDomainEvents();
        Tasks.Items.Add(Task);
        Projects.Items.Add(Project);
        Run = AgentRun.Queue(Task.Id, AgentRunKind.Analyst, 10_000, RunLimits.Default, Actor.Human(Reporter), Created).Value;
        Ok(Run.Start(Created));
        Run.ClearDomainEvents();
        Provider = AiProviderConfig.Configure(
            ProviderKind.Ollama, "llama3.1", new Uri("http://localhost:11434"), null, 10_000, UserId.New(), Role.Admin, Created).Value;
    }

    public UserId Reporter { get; } = UserId.New();

    public Project Project { get; }

    public TaskItem Task { get; }

    public AgentRun Run { get; private set; }

    public AiProviderConfig Provider { get; }

    public AnalystOptions Options { get; set; } = AnalystOptions.Default;

    public FakeRefinementRoundRepository Rounds { get; } = new();

    public FakeTaskItemRepository Tasks { get; } = new();

    public FakeProjectRepository Projects { get; } = new();

    public FakeRepositoryContextProvider Repository { get; } = new();

    public FakeActivityEntryRepository Activity { get; } = new();

    public FakeAgentRunLog Log { get; } = new();

    public FakeStructuredCallHelper Calls { get; } = new();

    public FakePromptBuilder Prompts { get; } = new();

    /// <summary>The real task memory provider (task 3.7, C17) with the default share.</summary>
    public TaskPilot.Domain.Agents.Memory.ITaskMemoryProvider Memory { get; set; } =
        new TaskPilot.Domain.Agents.Memory.TaskMemoryProvider(new CharacterTokenEstimator(), AgentRuntimeOptions.DefaultMemoryShare);

    public FixedClock Clock { get; } = new(Now);

    public PromptPlan Plan => Assert.Single(Calls.Plans);

    public string SectionText(string name) => Assert.Single(Plan.Sections, s => s.Name == name).Content;

    public static void Ok(Result result) => Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);

    public static Score ScoreOf(int value) => Score.Create(value).Value;

    public static AnalystOutput Ready(int score = 5, string rationale = Rationale) => new([], ScoreOf(score), true, rationale);

    public static AnalystOutput NotReady(params string[] questions) => new(questions, ScoreOf(5), false, Rationale);

    /// <summary>Replaces <see cref="Run"/> with a Running manual retry.</summary>
    public void UseRetryRun()
    {
        Run = AgentRun.Queue(
            Task.Id, AgentRunKind.Analyst, 10_000, RunLimits.Default, Actor.Human(Reporter), Created, AgentRunTrigger.Retry).Value;
        Ok(Run.Start(Created));
        Run.ClearDomainEvents();
    }

    public AnalystRunHandler Handler() =>
        new(Rounds, Tasks, Projects, Repository, Options, Log, Memory);

    /// <summary>The handler's own outcome (its effects not applied yet), as the executor receives it.</summary>
    public AgentRunOutcome? HandlerOutcome { get; private set; }

    /// <summary>
    /// Runs the handler, then, like the executor's success path, applies its effects (the fakes hand out the stored instances, so
    /// the "fresh" task is the same object the test may have changed during the call). Returns the final outcome.
    /// </summary>
    public async Task<AgentRunOutcome> RunAsync(CancellationToken cancellationToken = default)
    {
        var outcome = await Handler().ExecuteAsync(
            new AgentRunContext(Run, Task, Project.Id, Provider, Calls, Prompts, Clock, NotSupportedStageRecorder.Instance), cancellationToken);
        return await ApplyAsync(outcome);
    }

    /// <summary>Applies the effects of a handler outcome as the executor does (no effects: the outcome unchanged).</summary>
    public async Task<AgentRunOutcome> ApplyAsync(AgentRunOutcome outcome)
    {
        HandlerOutcome = outcome;
        if (outcome.Effects is not { } effects)
        {
            return outcome;
        }

        // A tracked read, as the executor does (the fake hands out the stored instance).
        var fresh = await Tasks.GetByIdAsync(Task.Id) ?? throw new InvalidOperationException("The task is gone.");
        return await effects.ApplyAsync(new AgentRunApplyContext(Run, fresh, Clock.GetUtcNow()), CancellationToken.None);
    }

    public AgentRunOutcome Script(params AnalystOutput[] outputs)
    {
        Calls.Outputs.AddRange(outputs);
        return RunAsync().GetAwaiter().GetResult();
    }

    /// <summary>Adds a round with agent question comments (as an earlier run would have) and returns it.</summary>
    public RefinementRound AddRound(params string[] questions)
    {
        var drafts = questions
            .Select(q => new QuestionDraft(q, Task.AddComment(Actor.Agent(), $"Question: {q}", null, Created).Value.Id))
            .ToList();
        var round = RefinementRound.Create(Task.Id, Rounds.Items.Count, Options.MaxRounds, Rounds.Items.Count, AnalystOptions.DefaultMaxManualRounds, false, ScoreOf(3), drafts, "Earlier rationale.", AgentRunId.New(), Created).Value;
        round.ClearDomainEvents();
        Rounds.Items.Add(round);
        Task.ClearDomainEvents();
        return round;
    }

    /// <summary>Answers every open question with a human comment "Answer to: ...".</summary>
    public void AnswerAll(RefinementRound round)
    {
        foreach (var question in round.Questions.Where(q => !q.IsAnswered))
        {
            var answer = Task.AddComment(Actor.Human(Reporter), $"Answer to: {question.Text}", null, Created.AddMinutes(5)).Value;
            Ok(round.AnswerQuestion(question.Id, answer.Id, Created.AddMinutes(5)));
        }

        Task.ClearDomainEvents();
    }

    /// <summary>Adds a round, answers it and evaluates it NeedsAnotherRound (a closed earlier round).</summary>
    public RefinementRound AddClosedRound(params string[] questions)
    {
        var round = AddRound(questions);
        AnswerAll(round);
        Ok(round.Evaluate(RefinementOutcome.NeedsAnotherRound, ScoreOf(3), "Still unclear.", AgentRunId.New(), Created.AddMinutes(10)));
        round.ClearDomainEvents();
        return round;
    }

    /// <summary>Links a repository to the project and records a successful sync of its default branch "main".</summary>
    public void LinkSyncedRepository()
    {
        Ok(Project.LinkRepository(
            RepositoryUrl.Create("https://github.com/org/repo.git").Value, BranchName.Create("main").Value, null, Role.Admin, []));
        var link = Project.RepositoryLink!;
        Project.MarkSyncQueued(link.Id, Created);
        Project.MarkSyncStarted(link.Id, Created);
        var sha = CommitSha.Create(new string('a', 40)).Value;
        Project.RecordSyncSucceeded(link.Id, sha, 10, [new RepositoryBranch(link.DefaultBranch, sha, Created)], Created);
        Project.ClearDomainEvents();
    }

    public List<Comment> AgentCommentsSince(DateTimeOffset at) =>
        Task.Comments.Where(c => c.Author.IsAgent && c.CreatedAt >= at).ToList();
}
