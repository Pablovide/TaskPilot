using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Projects.Access;

/// <summary>
/// The single per-project access check of the application (U3, B4, ADR 0074): an administrator reaches every existing project,
/// a member only the projects granted to one of their teams. A missing resource and an inaccessible one are the same answer,
/// the resource's own not-found error, never 403 (ADR 0033). Every service whose operation has <c>x-authz: ProjectAccess</c>
/// loads its project or task through this guard; <see cref="ProjectAccessCoverage"/> lists which operations do.
/// </summary>
/// <remarks>
/// The rule itself (admin or team grant) is evaluated by <see cref="IProjectAccessService"/>, which reads the caller and the
/// database per request, so a revoked grant or a removed member takes effect on the next request. Lists cannot call a
/// per-project guard; the read stores filter with the SQL twin of this rule (<c>ProjectVisibility.VisibleTo</c>).
/// </remarks>
public sealed class ProjectAccessGuard(
    IProjectRepository projects,
    ITaskItemRepository tasks,
    IProjectAccessService access)
{
    /// <summary>The project, or <see cref="ProjectErrors.NotFound"/> when it is missing or the caller has no access.</summary>
    public async Task<Result<Project>> GetProjectAsync(ProjectId projectId, CancellationToken cancellationToken = default)
    {
        var project = await projects.GetByIdAsync(projectId, cancellationToken);
        if (project is null || !await access.CanAccessAsync(projectId, cancellationToken))
        {
            return Result.Failure<Project>(ProjectErrors.NotFound);
        }

        return Result.Success(project);
    }

    /// <summary>
    /// The task and its project, or <see cref="TaskErrors.NotFound"/> when the task is missing, its project row is missing or the
    /// caller has no access to the project.
    /// </summary>
    // DECISION: a task whose project row is missing cannot be reached by anyone; answer like a missing task (kept from 3.1).
    public async Task<Result<AccessibleTask>> GetTaskAsync(TaskItemId taskId, CancellationToken cancellationToken = default)
    {
        var task = await tasks.GetByIdAsync(taskId, cancellationToken);
        if (task is null || !await access.CanAccessAsync(task.ProjectId, cancellationToken))
        {
            return Result.Failure<AccessibleTask>(TaskErrors.NotFound);
        }

        var project = await projects.GetByIdAsync(task.ProjectId, cancellationToken);
        return project is null
            ? Result.Failure<AccessibleTask>(TaskErrors.NotFound)
            : Result.Success(new AccessibleTask(task, project));
    }

    /// <summary>Whether the caller may reach the project (false for a missing project). Prefer <see cref="GetProjectAsync"/>.</summary>
    public Task<bool> CanAccessAsync(ProjectId projectId, CancellationToken cancellationToken = default) =>
        access.CanAccessAsync(projectId, cancellationToken);

    /// <summary>The same rule for another user, e.g. an assignee (admin: all; member: a granted team; inactive or unknown: none).</summary>
    public Task<bool> CanUserAccessAsync(ProjectId projectId, UserId userId, CancellationToken cancellationToken = default) =>
        access.CanUserAccessAsync(projectId, userId, cancellationToken);
}
