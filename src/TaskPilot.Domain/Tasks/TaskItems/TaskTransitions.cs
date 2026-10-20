using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tasks.TaskItems;

/// <summary>Single entry point for board drag and drop: which <see cref="TaskItem"/> command a column change means.</summary>
public static class TaskTransitions
{
    // DECISION: the mapping depends only on (from, to). The actor is not an input because every command
    // accepts a human or the agent; who may drag is an authorization concern of the API.
    // DECISION: a human drag Backlog -> ToDo is not allowed (D4). Backlog -> ToDo happens only through
    // TaskItem.PromoteToToDo with a ReadyRefinement, so the score always comes from a confirmed round.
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
            (TaskStatus.ToDo, TaskStatus.Doing) => Result.Success(BoardDragCommand.StartDoing),
            (TaskStatus.Doing, TaskStatus.Review) => Result.Success(BoardDragCommand.SendToReview),
            (TaskStatus.Review, TaskStatus.Doing) => Result.Success(BoardDragCommand.ReturnToDoing),
            (TaskStatus.Review, TaskStatus.Done) => Result.Success(BoardDragCommand.Complete),
            (TaskStatus.ToDo or TaskStatus.Doing or TaskStatus.Review, TaskStatus.Backlog) =>
                Result.Success(BoardDragCommand.ReturnToBacklog),
            _ => Result.Failure<BoardDragCommand>(TaskErrors.InvalidTransition),
        };
    }
}
