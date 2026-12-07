using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tasks.TaskItems;

/// <summary>Single entry point for board drag and drop: which <see cref="TaskItem"/> command a column change means.</summary>
public static class TaskTransitions
{
    // DECISION: the mapping depends only on (from, to). The actor is not an input because every command
    // accepts a human or the agent; who may drag is an authorization concern of the API.
    // DECISION: a drag Backlog -> ToDo is allowed since ADR 0069 (supersedes ADR 0015 / D4): it maps to
    // PromoteManually, which takes a human-chosen score. The refinement-based TaskItem.PromoteToToDo stays a separate,
    // non-drag path (PromoteTask) so a confirmed round can still set the score.
    // DECISION: a drag never maps to EscalateForMissingContext (agent-driven) nor to PromoteToToDo.
    public static Result<BoardDragCommand> ForDrag(TaskStatus from, TaskStatus to)
    {
        if (!Enum.IsDefined(from))
        {
            throw new ArgumentOutOfRangeException(nameof(from), from, "Unknown task status.");
        }

        if (!Enum.IsDefined(to))
        {
            throw new ArgumentOutOfRangeException(nameof(to), to, "Unknown task status.");
        }

        return (from, to) switch
        {
            (TaskStatus.Backlog, TaskStatus.ToDo) => Result.Success(BoardDragCommand.PromoteManually),
            (TaskStatus.ToDo, TaskStatus.Doing) => Result.Success(BoardDragCommand.StartDoing),
            (TaskStatus.Doing, TaskStatus.Review) => Result.Success(BoardDragCommand.SendToReview),
            (TaskStatus.Review, TaskStatus.Doing) => Result.Success(BoardDragCommand.ReturnToDoing),
            (TaskStatus.Review, TaskStatus.Done) => Result.Success(BoardDragCommand.Complete),
            (TaskStatus.Doing or TaskStatus.Review or TaskStatus.Done, TaskStatus.ToDo) =>
                Result.Success(BoardDragCommand.ReturnToToDo),
            (TaskStatus.ToDo or TaskStatus.Doing or TaskStatus.Review or TaskStatus.Done, TaskStatus.Backlog) =>
                Result.Success(BoardDragCommand.ReturnToBacklog),
            _ => Result.Failure<BoardDragCommand>(TaskErrors.InvalidTransition),
        };
    }
}
