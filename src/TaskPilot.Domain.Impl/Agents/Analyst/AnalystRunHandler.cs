using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Llm.Schemas;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Agents.Analyst;

/// <summary>
/// The Analyst run (R7, R8, ADR 0119): checks the task, builds the prompt sections, makes one structured call for an
/// <see cref="AnalystOutput"/> validated by <see cref="AnalystOutputValidator"/>, then stages the round, comment and promotion
/// effects.
/// </summary>
/// <remarks>
/// <para>Contract with the executor (ADR 0115), stated here because the handler relies on it:</para>
/// <list type="bullet">
/// <item>The handler never saves and never changes the run's status. It returns <see cref="AgentRunOutcome.Succeeded"/> after
/// staging its effects; the executor commits them with <c>Succeed</c> in one unit of work (R8).</item>
/// <item>Nothing is staged before the structured call returns: the helper commits the run's usage after each attempt, and a
/// comment added earlier to the tracked task would be committed with it. The start checks only read.</item>
/// <item>A terminal outcome of the helper (C4) is returned unchanged; the executor then discards nothing, because nothing was
/// staged.</item>
/// <item>Cancellation is checked once more right before staging; an <see cref="OperationCanceledException"/> propagates and the
/// executor discards whatever is tracked, so a cancelled run persists none of its effects (R5).</item>
/// </list>
/// </remarks>
public sealed class AnalystRunHandler(
    IRefinementRoundRepository rounds,
    ITaskItemRepository tasks,
    IProjectRepository projects,
    IRepositoryContextProvider repositoryContext,
    IActivityEntryRepository activity,
    AnalystOptions options,
    IAgentRunLog log) : IAgentRunHandler
{
    /// <summary>The Warning event name when the repository context is unavailable for another reason than RepositoryNotSynced.</summary>
    public const string RepositoryContextUnavailableEvent = "Analyst.RepositoryContextUnavailable";

    public AgentRunKind Kind => AgentRunKind.Analyst;

    public async Task<AgentRunOutcome> ExecuteAsync(AgentRunContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var task = context.Task;
        var run = context.Run;

        // R7 / C4: the task may have moved or been blocked between queueing and start; fail and post nothing.
        if (task.Status != TaskStatus.Backlog)
        {
            return AgentRunOutcome.Failed(AgentRunReasons.TaskNotInBacklog);
        }

        if (task.Blocked is not null)
        {
            return AgentRunOutcome.Failed(AgentRunReasons.TaskBlocked);
        }

        var taskRounds = await rounds.GetByTaskAsync(task.Id, cancellationToken);
        // Lead fix (3.6 phase 5, WS5b defect): GetByTaskAsync reads without tracking, so its rounds carry no row version and an
        // Evaluate on one of them saved `WHERE Version IS NULL` (no row, PreconditionFailed). The open round, the only one the
        // effects change, is read tracked so its version is the one loaded.
        var open = taskRounds.Any(r => r.Outcome == RefinementOutcome.Open)
            ? await rounds.GetLatestOpenByTaskAsync(task.Id, cancellationToken)
            : null;

        // DECISION: the queue pre-checks (C10, C11) exclude both cases below; if a run still starts in one (a race with another
        // writer), the model is not called and the run fails with the generic C4 text. Rejected: calling the model and failing at
        // Evaluate/Create, which would spend tokens for an outcome that cannot be stored.
        if (open is not null && open.Questions.Any(q => !q.IsAnswered))
        {
            return AgentRunOutcome.Failed(AgentRunReasons.Unexpected);
        }

        if (open is null && taskRounds.Count >= options.MaxRounds)
        {
            return AgentRunOutcome.Failed(AgentRunReasons.Unexpected);
        }

        var project = await projects.GetByIdAsync(context.ProjectId, cancellationToken);
        var callBudget = AnalystPromptInput.CallBudget(run.TokenBudget, run.TokenUsage.Total, options.MaxOutputTokens);
        var repositoryBudget = AnalystPromptInput.RepositoryBudget(callBudget, options.RepositoryContextShare);
        var repositoryText = await RepositoryTextAsync(context, project, repositoryBudget, cancellationToken);

        var roundNumber = open?.RoundNumber ?? taskRounds.Count + 1;
        var sections = AnalystPromptInput.BuildSections(
            task, TaskKey(project, task), taskRounds, repositoryText, roundNumber, options.MaxRounds, options.MaxQuestionsPerRound,
            callBudget, repositoryBudget);
        var plan = context.Prompts.CreatePlan(
            AnalystPromptInput.Template, sections, LlmOutputSchemas.For<AnalystOutput>(), options.MaxOutputTokens, options.Temperature);

        // DECISION: the handler records its template id (C6); the run is Running, so this cannot fail. Recording it again in the
        // runtime is harmless (same value).
        run.RecordPromptTemplate(AnalystPromptInput.Template.ToString());

        var asked = taskRounds.SelectMany(r => r.Questions).Select(q => q.Text).ToList();
        var call = await context.Calls.CallAsync<AnalystOutput>(
            run, plan, output => AnalystOutputValidator.Validate(output, options.MaxQuestionsPerRound, asked), cancellationToken);
        if (!call.IsSuccess)
        {
            return call.Outcome;
        }

        cancellationToken.ThrowIfCancellationRequested();

        var effects = new AnalystEffects(rounds, tasks, activity, options);
        var applied = await effects.ApplyAsync(
            run, task, open, taskRounds.Count, call.Value, context.Clock.GetUtcNow(), cancellationToken);

        return applied.IsSuccess ? AgentRunOutcome.Succeeded() : AgentRunOutcome.Failed(AgentRunReasons.Unexpected);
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
