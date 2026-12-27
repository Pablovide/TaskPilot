namespace TaskPilot.Domain.Tasks.TaskItems;

/// <summary>Which move removed the assignee (ADR 0158).</summary>
public enum UnassignReason
{
    MovedToBacklog = 0,
    MovedToToDo = 1,
}
