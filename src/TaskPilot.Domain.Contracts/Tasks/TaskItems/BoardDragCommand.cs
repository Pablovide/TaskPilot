namespace TaskPilot.Domain.Tasks.TaskItems;

/// <summary>The <see cref="TaskItem"/> command a board drag between two columns maps to.</summary>
public enum BoardDragCommand
{
    StartDoing = 0,
    SendToReview = 1,
    ReturnToDoing = 2,
    Complete = 3,
    ReturnToBacklog = 4,
    PromoteManually = 5,
    ReturnToToDo = 6,
}
