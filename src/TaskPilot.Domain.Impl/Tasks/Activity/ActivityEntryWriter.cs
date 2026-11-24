using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>Shared tail of every activity handler: build the entry (no token usage) and add it. Never saves.</summary>
internal static class ActivityEntryWriter
{
    public static async Task<Result> AddAsync(
        IActivityEntryRepository activity,
        TaskItemId taskId,
        Actor actor,
        ActivityType type,
        string data,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        var created = ActivityEntry.Create(taskId, actor, type, data, tokenUsage: null, occurredAt);
        if (created.IsFailure)
        {
            return Result.Failure(created.Error);
        }

        await activity.AddAsync(created.Value, cancellationToken);

        return Result.Success();
    }

    /// <summary>The key of a task (project key, dash, number) or <c>null</c> when the project is not found.</summary>
    public static async Task<string?> ResolveKeyAsync(
        IProjectRepository projects, ProjectId projectId, TaskNumber number, CancellationToken cancellationToken)
    {
        var project = await projects.GetByIdAsync(projectId, cancellationToken);

        return project is null ? null : $"{project.Key.Value}-{number}";
    }

    /// <summary>
    /// Key of a link target (C13): same project as the source (A6), so the source project's key plus the target's number.
    /// <c>null</c> when anything cannot be resolved; the entry is then written without <c>targetKey</c>.
    /// </summary>
    public static async Task<string?> ResolveTargetKeyAsync(
        ITaskItemRepository tasks,
        IProjectRepository projects,
        TaskItemId sourceId,
        TaskItemId targetId,
        CancellationToken cancellationToken)
    {
        var source = await tasks.GetByIdAsync(sourceId, cancellationToken);
        var target = await tasks.GetByIdAsync(targetId, cancellationToken);

        return source is null || target is null
            ? null
            : await ResolveKeyAsync(projects, source.ProjectId, target.Number, cancellationToken);
    }
}
