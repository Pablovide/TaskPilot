using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Projects.Access;

/// <summary>A task the caller may reach, with its project.</summary>
public sealed record AccessibleTask(TaskItem Task, Project Project);
