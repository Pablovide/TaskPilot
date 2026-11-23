using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Tasks.Queries;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Commands;

/// <summary>
/// AddLink and RemoveLink (A6, C7, C9, C10, ADR 0091). Links are directional metadata: they never change a task's status or its
/// blocked flag (ADR 0017). AddLink is append-only (no If-Match, ADR 0039); RemoveLink requires If-Match like every If-Match operation.
/// </summary>
public sealed class LinkCommands(TaskWriteGuard guard, ITaskItemRepository tasks)
{
    public async Task<Result<TaskLinkReadModel>> AddAsync(
        CommandUser user, AddLinkInput input, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(input);

        // DECISION (A6, done tasks): a Done task keeps accepting links (metadata); the domain has no status rule for AddLink.
        return await guard.RunAppendOnlyAsync(async ct =>
        {
            var loaded = await guard.LoadAsync(TaskItemId.From(input.TaskId), expectedVersion: null, ct);
            if (loaded.IsFailure)
            {
                return Result.Failure<TaskLinkReadModel>(loaded.Error);
            }

            var (task, project, _) = loaded.Value;

            // C7: a missing target, a target of another project and (therefore) a target the caller cannot see all answer the same
            // Tasks.LinkTargetInvalid, so the answer never tells which tasks exist. The caller reaches the source's project (the
            // guard above), so "same project" already implies "visible"; a target of another project is refused even when the
            // caller can see that project too (A6).
            var target = await tasks.GetByIdAsync(TaskItemId.From(input.TargetTaskId), ct);
            if (target is null || target.ProjectId != task.ProjectId)
            {
                return Result.Failure<TaskLinkReadModel>(TaskErrors.LinkTargetInvalid);
            }

            var linkType = input.LinkType ?? LinkType.RelatesTo;
            var added = task.AddLink(target.Id, user.Actor, now, linkType);
            if (added.IsFailure)
            {
                return Result.Failure<TaskLinkReadModel>(added.Error);
            }

            var saved = await guard.SaveAsync(loaded.Value, expectedVersion: null, ct);
            if (saved.IsFailure)
            {
                return Result.Failure<TaskLinkReadModel>(saved.Error);
            }

            return Result.Success(new TaskLinkReadModel(
                added.Value.Id.Value, target.Id.Value, linkType, $"{project.Key.Value}-{target.Number.Value}", target.Title, target.Status));
        }, cancellationToken);
    }

    public async Task<Result> RemoveAsync(
        CommandUser user, RemoveLinkInput input, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(input);

        var loaded = await guard.LoadAsync(TaskItemId.From(input.TaskId), input.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure(loaded.Error);
        }

        var removed = loaded.Value.Task.RemoveLink(TaskLinkId.From(input.LinkId), user.Actor, now);
        return removed.IsFailure
            ? removed
            : await guard.SaveAsync(loaded.Value, input.ExpectedVersion, cancellationToken);
    }
}
