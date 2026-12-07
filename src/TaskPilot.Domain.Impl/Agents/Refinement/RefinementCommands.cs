using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Projects;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Agents.Refinement;

public sealed class RefinementCommands(ProjectAccessGuard access, IRefinementRoundRepository rounds,
    ITaskItemRepository tasks, IOptimisticUnitOfWork unitOfWork, AnalystRunQueuer queuer)
{
    public async Task<Result<RefinementAnswerReadResult>> AnswerAsync(RefinementRoundId roundId, RefinementQuestionId questionId,
        UserId userId, string? body, DateTimeOffset now, CancellationToken ct = default)
    {
        var round = await rounds.GetByIdAsync(roundId, ct);
        if (round is null) return Result.Failure<RefinementAnswerReadResult>(TaskErrors.NotFound);
        var guarded = await access.GetTaskAsync(round.TaskItemId, ct);
        if (guarded.IsFailure) return Result.Failure<RefinementAnswerReadResult>(guarded.Error);
        if (guarded.Value.Project.Archived) return Result.Failure<RefinementAnswerReadResult>(ProjectErrors.Archived);
        var task = guarded.Value.Task;
        if (round.Outcome != RefinementOutcome.Open) return Result.Failure<RefinementAnswerReadResult>(RefinementErrors.NotOpen);
        var question = round.Questions.FirstOrDefault(q => q.Id == questionId);
        if (question is null) return Result.Failure<RefinementAnswerReadResult>(RefinementErrors.QuestionNotFound);
        if (question.IsAnswered) return Result.Failure<RefinementAnswerReadResult>(RefinementErrors.AlreadyAnswered);
        if (string.IsNullOrWhiteSpace(body)) return Result.Failure<RefinementAnswerReadResult>(TaskErrors.CommentBodyRequired);
        var comment = task.AddComment(Actor.Human(userId), body, null, now);
        if (comment.IsFailure) return Result.Failure<RefinementAnswerReadResult>(comment.Error);
        var answered = round.AnswerQuestion(questionId, comment.Value.Id, now);
        if (answered.IsFailure) return Result.Failure<RefinementAnswerReadResult>(answered.Error);
        await tasks.UpdateAsync(task, ct);
        await rounds.UpdateAsync(round, ct);
        var saved = await unitOfWork.SaveCheckedAsync(ct);
        if (saved.IsFailure) return Result.Failure<RefinementAnswerReadResult>(saved.Error);
        // F6 (ADR 0139): nothing is queued for a round that is no longer open or a task that left Backlog, and that is no error.
        if (round.Outcome != RefinementOutcome.Open || task.Status != TaskStatus.Backlog || round.Questions.Any(q => !q.IsAnswered))
            return Result.Success(new RefinementAnswerReadResult(round, false, null, null));
        var reevaluation = await queuer.QueueAsync(round.TaskItemId, userId, now, ct);
        return reevaluation.IsSuccess
            ? Result.Success(new RefinementAnswerReadResult(round, true, null, reevaluation.Value))
            : Result.Success(new RefinementAnswerReadResult(round, false, reevaluation.Error.Code, null));
    }

    public async Task<Result<RefinementRound>> ConfirmScoreAsync(RefinementRoundId roundId, int scoreValue, UserId userId,
        long? expectedVersion, DateTimeOffset now, CancellationToken ct = default)
    {
        var round = await rounds.GetByIdAsync(roundId, ct);
        if (round is null) return Result.Failure<RefinementRound>(TaskErrors.NotFound);
        var guarded = await access.GetTaskAsync(round.TaskItemId, ct);
        if (guarded.IsFailure) return Result.Failure<RefinementRound>(guarded.Error);
        if (guarded.Value.Project.Archived) return Result.Failure<RefinementRound>(ProjectErrors.Archived);
        var score = Score.Create(scoreValue);
        if (score.IsFailure) return Result.Failure<RefinementRound>(CommonErrors.ScoreInvalid);
        if (guarded.Value.Task.Status != TaskStatus.Backlog)
            return Result.Failure<RefinementRound>(RefinementErrors.AlreadyPromoted);
        if (round.Outcome != RefinementOutcome.Ready)
            return Result.Failure<RefinementRound>(RefinementErrors.NotReady);
        var changed = round.ConfirmScore(score.Value, userId);
        if (changed.IsFailure) return Result.Failure<RefinementRound>(changed.Error);
        await rounds.UpdateAsync(round, ct);
        var saved = expectedVersion is null
            ? await unitOfWork.SaveCheckedAsync(ct)
            : await unitOfWork.SaveCheckedAsync(ct);
        return saved.IsFailure ? Result.Failure<RefinementRound>(saved.Error) : Result.Success(round);
    }
}
