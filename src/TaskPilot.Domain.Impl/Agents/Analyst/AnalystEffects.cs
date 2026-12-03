using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Agents.Analyst;

/// <summary>
/// Stages the effects of a validated analyst output (R8, C7, C10, C17) on the tracked task and rounds. It never saves: the
/// executor commits everything with <c>Succeed</c> in one unit of work, or discards it on any other outcome.
/// </summary>
internal sealed class AnalystEffects(
    IRefinementRoundRepository rounds,
    ITaskItemRepository tasks,
    IActivityEntryRepository activity,
    AnalystOptions options)
{
    /// <summary>
    /// Applies <paramref name="output"/>. A failure is a domain rule the handler's start checks should have excluded; the handler
    /// then fails the run and the executor discards what was staged.
    /// </summary>
    /// <param name="run">The Running run (its id is recorded on the rounds).</param>
    /// <param name="task">The task (Backlog, not blocked at start).</param>
    /// <param name="open">The task's Open round, all questions answered, or null.</param>
    /// <param name="existingRounds">How many rounds the task has (C10).</param>
    /// <param name="output">The validated output.</param>
    /// <param name="now">From the run clock.</param>
    /// <param name="cancellationToken">Passed to the repositories.</param>
    public async Task<Result> ApplyAsync(
        AgentRun run,
        TaskItem task,
        RefinementRound? open,
        int existingRounds,
        AnalystOutput output,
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
            var created = RefinementRound.Create(task.Id, existingRounds, options.MaxRounds, score, [], rationale, run.Id, now);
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
            var first = await OpenRoundAsync(run, task, existingRounds, score, rationale, questions, now, cancellationToken);
            return first.IsFailure ? first : await TouchAsync(task, cancellationToken);
        }

        Result result;
        if (output.IsReady)
        {
            result = await PromoteAsync(task, evaluated, score, rationale, now, cancellationToken);
        }
        else if (existingRounds < options.MaxRounds)
        {
            result = await OpenRoundAsync(run, task, existingRounds, score, rationale, questions, now, cancellationToken);
        }
        else
        {
            // C10/R8: the last round was evaluated NeedsAnotherRound; no new round, a human decides.
            result = AddComments(task, now, AnalystComments.Proposed(evaluated.RoundNumber, score, rationale), AnalystComments.MaxRoundsReached);
        }

        return result.IsFailure ? result : await TouchAsync(task, cancellationToken);
    }

    private async Task<Result> PromoteAsync(
        TaskItem task, RefinementRound round, Score score, string rationale, DateTimeOffset now, CancellationToken cancellationToken)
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
        if (promoted.IsSuccess)
        {
            return promoted;
        }

        // R8: the round stays Ready, the run still succeeds, PromoteTask (3.1) can promote later; the timeline says why it did not.
        var entry = ActivityEntry.Create(
            task.Id,
            Actor.Agent(),
            ActivityType.RefinementEvaluated,
            RefinementEvaluatedActivityHandler.Data(
                round.RoundNumber, round.Outcome, round.ProposedScore.Value, round.ConfirmedScore?.Value, round.Questions.Count,
                promoted.Error.Code),
            tokenUsage: null,
            now);
        if (entry.IsFailure)
        {
            return Result.Failure(entry.Error);
        }

        await activity.AddAsync(entry.Value, cancellationToken);
        return Result.Success();
    }

    // C17 + ADR 0043: the preface, then one comment per question, each created before its question so the draft links its id.
    private async Task<Result> OpenRoundAsync(
        AgentRun run,
        TaskItem task,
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

        var created = RefinementRound.Create(task.Id, existingRounds, options.MaxRounds, score, drafts, rationale, run.Id, now);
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
