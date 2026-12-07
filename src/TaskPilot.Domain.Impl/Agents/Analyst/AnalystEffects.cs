using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Agents.Analyst;

/// <summary>
/// The effects of a validated analyst output (R8, C7, C10, C17), applied by the executor after the call on FRESH tracked state
/// (<see cref="IAgentRunEffects"/>, review 1 R1-01): it re-reads the project and the task's rounds, re-checks, and stages the
/// rounds, agent comments and promotion on the fresh task. It never saves: the executor commits everything with <c>Succeed</c>
/// in one unit of work, and on a concurrency conflict discards it and calls <see cref="ApplyAsync(AgentRunApplyContext, CancellationToken)"/>
/// again with the same output.
/// </summary>
/// <remarks>
/// Re-checks on the fresh state: project archived -> <c>Failed("The project is archived.")</c>, nothing written (R9, R1-03); the
/// task no longer in Backlog -> <c>Cancelled("Task left Backlog.")</c>, nothing written (F6, ADR 0139); the task blocked but still
/// in Backlog -> the round is still stored and the promotion takes the R8 failure branch (R1-02); an
/// Open round with an unanswered question or no round left (cannot happen while the run is active) -> the generic reason.
/// </remarks>
internal sealed class AnalystEffects(
    IRefinementRoundRepository rounds,
    ITaskItemRepository tasks,
    IProjectRepository projects,
    AnalystOptions options,
    AnalystOutput output) : IAgentRunEffects
{
    public async Task<AgentRunOutcome> ApplyAsync(AgentRunApplyContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var task = context.Task;
        var project = await projects.GetByIdAsync(task.ProjectId, cancellationToken);
        if (project is { Archived: true })
        {
            return AgentRunOutcome.Failed(AgentRunReasons.ProjectArchived);
        }

        // F6 (ADR 0139): rounds exist only for Backlog tasks. A move after this read conflicts at the commit (the task is
        // written below), so the executor re-applies and lands here.
        if (task.Status != TaskStatus.Backlog)
        {
            return AgentRunOutcome.Cancelled(AgentRunReasons.TaskNotInBacklog);
        }

        // Tracked: the open round is the only one the effects change. The count includes it.
        var open = await rounds.GetLatestOpenByTaskAsync(task.Id, cancellationToken);
        var taskRounds = await rounds.GetByTaskAsync(task.Id, cancellationToken);
        var existingRounds = taskRounds.Count;
        var chainRounds = RefinementChain.Count(taskRounds, context.Run.Trigger);
        if (open is not null && open.Questions.Any(q => !q.IsAnswered))
        {
            return AgentRunOutcome.Failed(AgentRunReasons.Unexpected);
        }

        var applied = await ApplyAsync(context.Run, task, open, chainRounds, existingRounds, context.Now, cancellationToken);
        return applied.IsSuccess ? AgentRunOutcome.Succeeded() : AgentRunOutcome.Failed(AgentRunReasons.Unexpected);
    }

    /// <summary>
    /// Stages the output on <paramref name="task"/> and <paramref name="open"/>. A failure is a domain rule the re-checks should
    /// have excluded; the run then fails and the executor discards what was staged.
    /// </summary>
    /// <param name="run">The Running run (its id is recorded on the rounds).</param>
    /// <param name="task">The task, freshly read: it may have been blocked or moved during the call.</param>
    /// <param name="open">The task's Open round, all questions answered, or null.</param>
    /// <param name="chainRounds">How many rounds belong to the current automatic chain (ADR 0139).</param>
    /// <param name="existingRounds">How many rounds the task has (C10).</param>
    /// <param name="now">From the run clock.</param>
    /// <param name="cancellationToken">Passed to the repositories.</param>
    private async Task<Result> ApplyAsync(
        AgentRun run,
        TaskItem task,
        RefinementRound? open,
        int chainRounds,
        int existingRounds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var score = output.ProposedScore;
        var rationale = output.Rationale.Trim();
        var questions = (output.Questions ?? []).Select(q => q.Trim()).ToList();
        var verdict = output.IsReady ? RefinementOutcome.Ready : RefinementOutcome.NeedsAnotherRound;

        RefinementRound evaluated;
        if (open is not null)
        {
            var evaluation = open.Evaluate(verdict, score, rationale, run.Id, now);
            if (evaluation.IsFailure)
            {
                return evaluation;
            }

            await rounds.UpdateAsync(open, cancellationToken);
            evaluated = open;
        }
        else if (output.IsReady)
        {
            // No Open round and ready at once: round N with zero questions, evaluated Ready immediately (R8, A-5).
            var created = RefinementRound.Create(
                task.Id, chainRounds, options.MaxRounds, existingRounds, options.MaxManualRounds, StartedByRetry(run),
                score, [], rationale, run.Id, now);
            if (created.IsFailure)
            {
                return created;
            }

            var evaluation = created.Value.Evaluate(RefinementOutcome.Ready, score, rationale, run.Id, now);
            if (evaluation.IsFailure)
            {
                return evaluation;
            }

            await rounds.AddAsync(created.Value, cancellationToken);
            evaluated = created.Value;
        }
        else
        {
            var first = await OpenRoundAsync(run, task, chainRounds, existingRounds, score, rationale, questions, now, cancellationToken);
            return first.IsFailure ? first : await TouchAsync(task, cancellationToken);
        }

        Result result;
        if (output.IsReady)
        {
            result = Promote(task, evaluated, score, rationale, now);
        }
        else if (RefinementChain.CanOpenRound(chainRounds, existingRounds, run.Trigger, options))
        {
            result = await OpenRoundAsync(run, task, chainRounds, existingRounds, score, rationale, questions, now, cancellationToken);
        }
        else
        {
            // C10/R8: the last round was evaluated NeedsAnotherRound; no new round, a human decides.
            result = AddComments(task, now, AnalystComments.Proposed(evaluated.RoundNumber, score, rationale), AnalystComments.MaxRoundsReached);
        }

        return result.IsFailure ? result : await TouchAsync(task, cancellationToken);
    }

    private static bool StartedByRetry(AgentRun run) => run.Trigger == AgentRunTrigger.Retry;

    private static Result Promote(TaskItem task, RefinementRound round, Score score, string rationale, DateTimeOffset now)
    {
        var preface = AddComments(task, now, AnalystComments.Ready(round.RoundNumber, score, rationale));
        if (preface.IsFailure)
        {
            return preface;
        }

        var ready = round.ToReadyRefinement();
        if (ready.IsFailure)
        {
            return Result.Failure(ready.Error);
        }

        var promoted = task.PromoteToToDo(ready.Value, Actor.Agent(), now);
        if (promoted.IsFailure)
        {
            // R8: the round stays Ready, the run still succeeds, PromoteTask (3.1) can promote later. The round's own
            // RefinementEvaluated entry says why (review 1 R1-15: one timeline entry, not two).
            round.RecordPromotionFailure(promoted.Error.Code);
        }

        return Result.Success();
    }

    // C17 + ADR 0043: the preface, then one comment per question, each created before its question so the draft links its id.
    private async Task<Result> OpenRoundAsync(
        AgentRun run,
        TaskItem task,
        int chainRounds,
        int existingRounds,
        Score score,
        string rationale,
        List<string> questions,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var preface = AddComments(task, now, AnalystComments.Proposed(existingRounds + 1, score, rationale));
        if (preface.IsFailure)
        {
            return preface;
        }

        var drafts = new List<QuestionDraft>(questions.Count);
        for (var i = 0; i < questions.Count; i++)
        {
            var comment = task.AddComment(Actor.Agent(), AnalystComments.Question(i + 1, questions.Count, questions[i]), null, now);
            if (comment.IsFailure)
            {
                return Result.Failure(comment.Error);
            }

            drafts.Add(new QuestionDraft(questions[i], comment.Value.Id));
        }

        var created = RefinementRound.Create(
            task.Id, chainRounds, options.MaxRounds, existingRounds, options.MaxManualRounds, StartedByRetry(run),
            score, drafts, rationale, run.Id, now);
        if (created.IsFailure)
        {
            return created;
        }

        await rounds.AddAsync(created.Value, cancellationToken);
        return Result.Success();
    }

    private static Result AddComments(TaskItem task, DateTimeOffset now, params string[] bodies)
    {
        foreach (var body in bodies)
        {
            var comment = task.AddComment(Actor.Agent(), body, null, now);
            if (comment.IsFailure)
            {
                return Result.Failure(comment.Error);
            }
        }

        return Result.Success();
    }

    private async Task<Result> TouchAsync(TaskItem task, CancellationToken cancellationToken)
    {
        await tasks.UpdateAsync(task, cancellationToken);
        return Result.Success();
    }
}
