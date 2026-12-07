using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Memory;
using TaskPilot.Domain.Agents.Llm.Schemas;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Agents.Analyst;

/// <summary>
/// The Analyst run (R7, R8, ADR 0119): checks the task and its project, builds the prompt sections, makes one structured call for
/// an <see cref="AnalystOutput"/> validated by <see cref="AnalystOutputValidator"/>, then returns the round, comment and promotion
/// effects (<see cref="AnalystEffects"/>) for the executor to apply on fresh state.
/// </summary>
/// <remarks>
/// <para>Contract with the executor (ADR 0115), stated here because the handler relies on it:</para>
/// <list type="bullet">
/// <item>The handler never saves, never stages and never changes the run's status. It returns
/// <see cref="AgentRunOutcome.Succeeded"/> with its effects; after the call the executor re-reads the run and the task tracked,
/// applies the effects and commits them with <c>Succeed</c> in one unit of work, re-applying them on a concurrency conflict
/// (R8, review 1 R1-01): a human writing to the task during the call never re-executes the run.</item>
/// <item>A terminal outcome of the helper (C4) is returned unchanged.</item>
/// <item>Cancellation is checked once more after the call; an <see cref="OperationCanceledException"/> propagates and the
/// executor writes nothing but the terminal transition (R5).</item>
/// </list>
/// </remarks>
public sealed class AnalystRunHandler(
    IRefinementRoundRepository rounds,
    ITaskItemRepository tasks,
    IProjectRepository projects,
    IRepositoryContextProvider repositoryContext,
    AnalystOptions options,
    IAgentRunLog log,
    ITaskMemoryProvider memory) : IAgentRunHandler
{
    /// <summary>The Warning event name when the repository context is unavailable for another reason than RepositoryNotSynced.</summary>
    public const string RepositoryContextUnavailableEvent = "Analyst.RepositoryContextUnavailable";

    public AgentRunKind Kind => AgentRunKind.Analyst;

    public async Task<AgentRunOutcome> ExecuteAsync(AgentRunContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var task = context.Task;
        var run = context.Run;

        // R7 / C4: the task may have moved or been blocked between queueing and start; post nothing. A task that left Backlog
        // cancels the run (F6, ADR 0139); the effects check it again after the call.
        if (task.Status != TaskStatus.Backlog)
        {
            return AgentRunOutcome.Cancelled(AgentRunReasons.TaskNotInBacklog);
        }

        if (task.Blocked is not null)
        {
            return AgentRunOutcome.Failed(AgentRunReasons.TaskBlocked);
        }

        // R9 (review 1 R1-03): an archived project takes no write; checked here (no model call) and again by the effects.
        var project = await projects.GetByIdAsync(context.ProjectId, cancellationToken);
        if (project is { Archived: true })
        {
            return AgentRunOutcome.Failed(AgentRunReasons.ProjectArchived);
        }

        // Read only (untracked): the effects read the open round again, tracked, after the call (review 1 R1-01, R1-06).
        var taskRounds = await rounds.GetByTaskAsync(task.Id, cancellationToken);
        var open = taskRounds.LastOrDefault(r => r.Outcome == RefinementOutcome.Open);

        // DECISION: the queue pre-checks (C10, C11) exclude both cases below; if a run still starts in one (a race with another
        // writer), the model is not called and the run fails with the generic C4 text. Rejected: calling the model and failing at
        // Evaluate/Create, which would spend tokens for an outcome that cannot be stored.
        if (open is not null && open.Questions.Any(q => !q.IsAnswered))
        {
            return AgentRunOutcome.Failed(AgentRunReasons.Unexpected);
        }

        var chainRounds = RefinementChain.Count(taskRounds, run.Trigger);
        if (open is null && !RefinementChain.CanOpenRound(chainRounds, taskRounds.Count, run.Trigger, options))
        {
            return AgentRunOutcome.Failed(AgentRunReasons.Unexpected);
        }

        var callBudget = AnalystPromptInput.CallBudget(run.TokenBudget, run.TokenUsage.Total, options.MaxOutputTokens);
        var repositoryBudget = AnalystPromptInput.RepositoryBudget(callBudget, options.RepositoryContextShare);
        var repositoryText = await RepositoryTextAsync(context, project, repositoryBudget, cancellationToken);

        var roundNumber = open?.RoundNumber ?? taskRounds.Count + 1;
        // The last round number the current chain may reach; equal to MaxRounds until a manual retry starts a new chain.
        var lastRound = Math.Min(taskRounds.Count - chainRounds + options.MaxRounds, options.MaxManualRounds);
        var sections = AnalystPromptInput.BuildSections(
            task, TaskKey(project, task), taskRounds, repositoryText, roundNumber, Math.Max(lastRound, roundNumber), options.MaxQuestionsPerRound,
            callBudget, repositoryBudget);

        // P4, C17 (task 3.7): the task's memory (hand-overs and run summaries) as the reserved, untrusted memory section. A task
        // without history adds nothing, so its prompt is exactly the 3.6 one.
        if (memory.Build(task, memory.BudgetFor(callBudget)) is { } memorySection)
        {
            sections = [.. sections, memorySection];
        }

        var plan = context.Prompts.CreatePlan(
            AnalystPromptInput.Template, sections, LlmOutputSchemas.For<AnalystOutput>(), options.MaxOutputTokens, options.Temperature);

        // DECISION: the handler records its template id (C6); the run is Running, so this cannot fail. Recording it again in the
        // runtime is harmless (same value).
        run.RecordPromptTemplate(AnalystPromptInput.Template.ToString());

        // DECISION (ADR 0139): a question a retry superseded before anybody answered it may be asked again; it is still unknown.
        // Rejected: counting it as asked, which would reject a correct new round three times and escalate the retry.
        var asked = taskRounds
            .SelectMany(r => r.Questions.Where(q => r.SupersededAt is null || q.IsAnswered))
            .Select(q => q.Text)
            .ToList();
        var call = await context.Calls.CallAsync<AnalystOutput>(
            run, plan, output => AnalystOutputValidator.Validate(output, options.MaxQuestionsPerRound, asked), cancellationToken);
        if (!call.IsSuccess)
        {
            return call.Outcome;
        }

        cancellationToken.ThrowIfCancellationRequested();

        return AgentRunOutcome.Succeeded(effects: new AnalystEffects(rounds, tasks, projects, options, call.Value));
    }

    private static string TaskKey(Project? project, TaskItem task) =>
        project is null ? $"#{task.Number}" : $"{project.Key.Value}-{task.Number}";

    // R7: context only from a successfully synced link, on its default branch, within the share of the call budget. The analyst
    // never triggers a sync. RepositoryNotSynced (the clone is gone) reads as no repository; any other failure also does, with
    // a Warning that carries only the error code.
    private async Task<string> RepositoryTextAsync(
        AgentRunContext context, Project? project, int repositoryBudget, CancellationToken cancellationToken)
    {
        if (project?.RepositoryLink is not { HasSuccessfulSync: true } link)
        {
            return AnalystPromptInput.NoRepositoryLinked;
        }

        if (repositoryBudget < 1)
        {
            return AnalystPromptInput.NoRepositoryBudget;
        }

        var query = $"{context.Task.Title}\n{context.Task.Description}".Trim();
        var request = RepositoryContextRequest.Create(
            context.ProjectId, link.DefaultBranch.Value, query, Math.Min(repositoryBudget, RepositoryContextRequest.MaxTokenBudget));
        if (request.IsFailure)
        {
            log.Warning(RepositoryContextUnavailableEvent, context.Run.Id, request.Error.Code);
            return AnalystPromptInput.NoRepositoryLinked;
        }

        // DECISION: only a failed Result is handled here; an exception from the provider propagates to the executor (retry ->
        // DLQ policy of R2). Rejected: a catch-all, which would also hide programming errors.
        var result = await repositoryContext.GetContextAsync(request.Value, cancellationToken);
        if (result.IsFailure)
        {
            if (result.Error.Code != ProjectErrors.RepositoryNotSynced.Code)
            {
                log.Warning(RepositoryContextUnavailableEvent, context.Run.Id, result.Error.Code);
            }

            return AnalystPromptInput.NoRepositoryLinked;
        }

        var synced = link.LastSyncedAt is { } at ? at.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'", System.Globalization.CultureInfo.InvariantCulture) : "unknown";
        return $"Commit: {result.Value.Commit}\nSynced at: {synced}\nBranch: {link.DefaultBranch.Value}\n\n{result.Value.Context}";
    }
}
