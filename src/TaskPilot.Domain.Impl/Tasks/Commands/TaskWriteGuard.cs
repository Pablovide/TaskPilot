using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Commands;

/// <summary>
/// The single place every task write goes through (A3, ADR 0070). Task 3.2 extends <see cref="LoadAsync"/> with role checks;
/// no command service repeats these steps.
/// </summary>
public sealed class TaskWriteGuard(
    ITaskItemRepository tasks,
    IProjectRepository projects,
    IProjectAccessService access,
    IOptimisticUnitOfWork unitOfWork)
{
    /// <summary>Attempts of an append-only command before it answers <see cref="ConcurrencyErrors.Conflict"/> (K4).</summary>
    public const int MaxAppendOnlyAttempts = 3;

    // DECISION: the access check uses IProjectAccessService, which reads the current user itself, so the guard does not
    // need the CommandUser; task 3.2 will pass it in when role rules need it.
    /// <summary>
    /// Steps 1 to 4 of A3: load the whole task (404 <see cref="TaskErrors.NotFound"/>), check project access (404, never 403),
    /// refuse an archived project (409 <see cref="ProjectErrors.Archived"/>), then compare <paramref name="expectedVersion"/>
    /// with the loaded version (412 <see cref="ConcurrencyErrors.PreconditionFailed"/>) before any domain rule runs.
    /// Pass <c>null</c> for append-only operations.
    /// </summary>
    public async Task<Result<GuardedTask>> LoadAsync(
        TaskItemId taskId, long? expectedVersion, CancellationToken cancellationToken = default)
    {
        var task = await tasks.GetByIdAsync(taskId, cancellationToken);
        if (task is null || !await access.CanAccessAsync(task.ProjectId, cancellationToken))
        {
            return Result.Failure<GuardedTask>(TaskErrors.NotFound);
        }

        // DECISION: a task whose project row is missing cannot be reached by anyone; answer like a missing task.
        var project = await projects.GetByIdAsync(task.ProjectId, cancellationToken);
        if (project is null)
        {
            return Result.Failure<GuardedTask>(TaskErrors.NotFound);
        }

        if (project.Archived)
        {
            return Result.Failure<GuardedTask>(ProjectErrors.Archived);
        }

        var loadedVersion = unitOfWork.GetLoadedVersion(task);
        if (expectedVersion is { } expected && expected != loadedVersion)
        {
            return Result.Failure<GuardedTask>(ConcurrencyErrors.PreconditionFailed);
        }

        return Result.Success(new GuardedTask(task, project, loadedVersion));
    }

    /// <summary>
    /// Step 6 of A3: saves with <paramref name="expectedVersion"/> (If-Match operations) or the loaded version (<c>null</c>,
    /// append-only operations) as the original value of the concurrency token. A token mismatch is
    /// <see cref="ConcurrencyErrors.PreconditionFailed"/>.
    /// </summary>
    public Task<Result> SaveAsync(GuardedTask guarded, long? expectedVersion, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(guarded);

        return unitOfWork.SaveChangesAsync(guarded.Task, expectedVersion ?? guarded.LoadedVersion, cancellationToken);
    }

    /// <summary>
    /// Runs an append-only command (CreateTask, AddComment) up to <see cref="MaxAppendOnlyAttempts"/> times: when an attempt
    /// fails with <see cref="ConcurrencyErrors.PreconditionFailed"/> the tracked state is discarded and the whole attempt
    /// starts again from a fresh load; after the last attempt the answer is <see cref="ConcurrencyErrors.Conflict"/>.
    /// Any other result, success or failure, is returned as is.
    /// </summary>
    public async Task<Result<T>> RunAppendOnlyAsync<T>(
        Func<CancellationToken, Task<Result<T>>> attempt, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(attempt);

        for (var number = 1; number <= MaxAppendOnlyAttempts; number++)
        {
            var result = await attempt(cancellationToken);
            if (result.IsSuccess || result.Error != ConcurrencyErrors.PreconditionFailed)
            {
                return result;
            }

            unitOfWork.DiscardChanges();
        }

        return Result.Failure<T>(ConcurrencyErrors.Conflict);
    }
}
