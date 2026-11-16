using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Commands;

/// <summary>What <see cref="TaskWriteGuard.LoadAsync"/> hands to a command: the tracked aggregate, its project and the version it was loaded with.</summary>
public sealed record GuardedTask(TaskItem Task, Project Project, long LoadedVersion);
