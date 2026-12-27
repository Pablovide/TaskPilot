using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.Queries;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tasks.Commands;

/// <summary>
/// The task write operations (K1-K9). Every method follows A3 through <see cref="TaskWriteGuard"/> and answers the task
/// re-read through <see cref="ITaskReadStore"/> so the write response equals what GetTask returns (K2).
/// DECISION: <c>now</c> is a parameter (the Api reads TimeProvider): the convention test DomainNeverReadsTheSystemClock forbids
/// reading a clock inside the Domain assemblies, which overrides the TimeProvider-in-constructor wording of K2/A9.
/// </summary>
public sealed class TaskCommands(
    TaskWriteGuard guard,
    ITaskItemRepository tasks,
    IProjectRepository projects,
    IRefinementRoundRepository rounds,
    IProjectAccessService access,
    IOptimisticUnitOfWork unitOfWork,
    ITaskReadStore readStore,
    IAgentAssignment agentAssignment,
    IAgentRunRepository runs)
{
    public async Task<Result<TaskDetailReadModel>> CreateAsync(
        ProjectId projectId, string? title, string? description, CommandUser user, DateTimeOffset now, CancellationToken ct = default)
    {
        var created = await guard.RunAppendOnlyAsync(async token =>
        {
            var accessible = await guard.Access.GetProjectAsync(projectId, token);
            if (accessible.IsFailure)
            {
                return Result.Failure<TaskItemId>(accessible.Error);
            }

            var project = accessible.Value;
            var number = project.ReserveTaskNumber();
            if (number.IsFailure)
            {
                return Result.Failure<TaskItemId>(number.Error);
            }

            if (title?.Trim().Length > TaskItem.TitleMaxLength)
            {
                return Result.Failure<TaskItemId>(TaskErrors.TitleTooLong);
            }

            if (description?.Trim().Length > TaskItem.DescriptionMaxLength)
            {
                return Result.Failure<TaskItemId>(TaskErrors.DescriptionTooLong);
            }

            // K5: end of Backlog.
            var position = ((await tasks.GetMaxPositionAsync(projectId, TaskStatus.Backlog, token)) ?? 0m) + 1m;
            var task = TaskItem.Create(projectId, number.Value, title, description, user.Actor, position, now);
            if (task.IsFailure)
            {
                return Result.Failure<TaskItemId>(task.Error);
            }

            await tasks.AddAsync(task.Value, token);
            await projects.UpdateAsync(project, token);

            var saved = await unitOfWork.SaveCheckedAsync(token);
            return saved.IsFailure ? Result.Failure<TaskItemId>(saved.Error) : Result.Success(task.Value.Id);
        }, ct);

        return created.IsFailure ? Result.Failure<TaskDetailReadModel>(created.Error) : await ReadAsync(created.Value, user, ct);
    }

    public Task<Result<TaskDetailReadModel>> UpdateAsync(
        TaskItemId taskId, long expectedVersion, UpdateTaskInput input, CommandUser user, DateTimeOffset now, CancellationToken ct = default) =>
        RunAsync(taskId, expectedVersion, user, g =>
        {
            if (!input.HasTitle && !input.HasDescription && input.Position is null)
            {
                return Result.Failure(TaskCommandErrors.EmptyPatch);
            }

            var task = g.Task;

            // DECISION: both edits run before the single save; EditDetails first (it validates everything and also refuses Done),
            // then Move. A failure of either leaves nothing saved, so a patch is all or nothing.
            if (input.HasTitle || input.HasDescription)
            {
                // EditDetails needs both texts: an absent field keeps its current value (K8).
                var edited = task.EditDetails(
                    input.HasTitle ? input.Title : task.Title,
                    input.HasDescription ? input.Description : task.Description,
                    user.Actor,
                    now);
                if (edited.IsFailure)
                {
                    return edited;
                }
            }

            return input.Position is { } position ? task.Move(position, now) : Result.Success();
        }, ct);

    public Task<Result<TaskDetailReadModel>> MoveAsync(
        TaskItemId taskId, long expectedVersion, MoveTaskInput input, CommandUser user, DateTimeOffset now, CancellationToken ct = default) =>
        RunMoveWithRetryAsync(taskId, expectedVersion, user, async g =>
        {
            var task = g.Task;

            if (input.To == task.Status)
            {
                if (input.Score is not null) return Result.Failure(TaskErrors.ScoreNotAllowed);
                return input.Position is { } reorderPosition
                    ? task.Move(reorderPosition, now)
                    : Result.Failure(TaskErrors.InvalidTransition);
            }

            var drag = TaskTransitions.ForDrag(task.Status, input.To);
            if (drag.IsFailure)
            {
                return Result.Failure(drag.Error);
            }

            Score? score = null;
            if (drag.Value == BoardDragCommand.PromoteManually)
            {
                if (input.Score is { } raw)
                {
                    var parsed = Score.Create(raw);
                    if (parsed.IsFailure)
                    {
                        return Result.Failure(parsed.Error);
                    }
                    score = parsed.Value;
                }
            }
            else if (input.Score is not null)
            {
                return Result.Failure(TaskErrors.ScoreNotAllowed);
            }

            var statusChanges = input.To != task.Status;
            if (statusChanges && (await runs.GetActiveByTaskAsync(task.Id, ct)).Count > 0)
            {
                return Result.Failure(TaskErrors.AgentRunActive);
            }

            var targetPosition = input.To == TaskStatus.Done ? (decimal?)null : input.Position
                ?? ((await tasks.GetMaxPositionAsync(task.ProjectId, input.To, ct)) ?? 0m) + 1m;

            // DECISION: apply the column command before the position. Reopening Done is a domain transition which rejects a
            // preliminary Move while the aggregate still has Done status.
            var changed = drag.Value switch
            {
                BoardDragCommand.PromoteManually => task.PromoteManually(score, user.Actor, now),
                BoardDragCommand.StartDoing => task.StartDoing(user.Actor, now),
                BoardDragCommand.SendToReview => task.SendToReview(user.Actor, now),
                BoardDragCommand.ReturnToDoing => task.ReturnToDoing(user.Actor, now),
                BoardDragCommand.Complete => task.Complete(user.Actor, now),
                BoardDragCommand.ReturnToBacklog => task.ReturnToBacklog(user.Actor, now),
                BoardDragCommand.ReturnToToDo => task.ReturnToToDo(user.Actor, now),
                _ => Result.Failure(TaskErrors.InvalidTransition),
            };
            if (changed.IsFailure || targetPosition is null)
            {
                return changed;
            }
            return task.Move(targetPosition.Value, now);
        }, ct);

    private async Task<Result<TaskDetailReadModel>> RunMoveWithRetryAsync(
        TaskItemId taskId, long expectedVersion, CommandUser user, Func<GuardedTask, Task<Result>> command, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= TaskWriteGuard.MaxAppendOnlyAttempts; attempt++)
        {
            var loaded = await guard.LoadAsync(taskId, expectedVersion, ct);
            if (loaded.IsFailure)
            {
                return Result.Failure<TaskDetailReadModel>(loaded.Error);
            }

            var applied = await command(loaded.Value);
            if (applied.IsFailure)
            {
                return Result.Failure<TaskDetailReadModel>(applied.Error);
            }

            await tasks.UpdateAsync(loaded.Value.Task, ct);
            var saved = await guard.SaveAsync(loaded.Value, expectedVersion, ct);
            if (saved.IsSuccess)
            {
                return await ReadAsync(taskId, user, ct);
            }

            if (saved.Error != ConcurrencyErrors.PreconditionFailed)
            {
                return Result.Failure<TaskDetailReadModel>(saved.Error);
            }

            if (attempt < TaskWriteGuard.MaxAppendOnlyAttempts)
            {
                unitOfWork.DiscardChanges();
            }
        }

        // A task version mismatch is reported by the guard as 412. A persistent linked-project conflict also stays 412,
        // because a Move is a conditional request with If-Match, not an append-only write.
        return Result.Failure<TaskDetailReadModel>(ConcurrencyErrors.PreconditionFailed);
    }

    public Task<Result<TaskDetailReadModel>> PromoteAsync(
        TaskItemId taskId, long expectedVersion, RefinementRoundId roundId, CommandUser user, DateTimeOffset now, CancellationToken ct = default) =>
        RunAsync(taskId, expectedVersion, user, async g =>
        {
            // DECISION: a round that does not exist and a round of another task both answer Tasks.RoundMismatch (400), so the
            // endpoint does not reveal rounds of tasks the caller cannot see.
            var round = await rounds.GetByIdAsync(roundId, ct);
            if (round is null || round.TaskItemId != g.Task.Id)
            {
                return Result.Failure(TaskErrors.RoundMismatch);
            }

            var ready = round.ToReadyRefinement();
            return ready.IsFailure
                ? Result.Failure(ready.Error)
                : g.Task.PromoteToToDo(ready.Value, user.Actor, now);
        }, ct);

    public Task<Result<TaskDetailReadModel>> BlockAsync(
        TaskItemId taskId, long expectedVersion, string? reason, CommandUser user, DateTimeOffset now, CancellationToken ct = default) =>
        RunAsync(taskId, expectedVersion, user, g => g.Task.FlagBlocked(reason, user.Actor, now), ct);

    public Task<Result<TaskDetailReadModel>> UnblockAsync(
        TaskItemId taskId, long expectedVersion, CommandUser user, DateTimeOffset now, CancellationToken ct = default) =>
        RunAsync(taskId, expectedVersion, user, g => g.Task.ClearBlock(user.Actor, now), ct);

    /// <summary>
    /// AssignTask (K7, P3). Every path that involves the agent (the new assignee is the agent, or the current assignee is) is
    /// delegated to <see cref="IAgentAssignment"/> (C12); the human-only paths stay here. A result with a run means 202.
    /// </summary>
    public async Task<Result<AssignTaskResult>> AssignAsync(
        TaskItemId taskId, long expectedVersion, AssignTaskInput input, CommandUser user, DateTimeOffset now, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        // DECISION (C12): the current assignee is read before the guard only to choose the path; both paths run the full guard
        // (404, 412) themselves, so a missing or inaccessible task answers the same whichever path is taken.
        var current = input.Assignee.IsAgent ? null : await tasks.GetByIdAsync(taskId, ct);
        if (input.Assignee.IsAgent || current?.Assignee is { IsAgent: true })
        {
            return await agentAssignment.AssignAsync(taskId, expectedVersion, input, user, now, ct);
        }

        var assigned = await AssignHumanAsync(taskId, expectedVersion, input, user, now, ct);
        return assigned.IsFailure
            ? Result.Failure<AssignTaskResult>(assigned.Error)
            : Result.Success(new AssignTaskResult(assigned.Value, null));
    }

    private Task<Result<TaskDetailReadModel>> AssignHumanAsync(
        TaskItemId taskId, long expectedVersion, AssignTaskInput input, CommandUser user, DateTimeOffset now, CancellationToken ct) =>
        RunAsync(taskId, expectedVersion, user, async g =>
        {
            var task = g.Task;

            // A6: unknown, inactive and project-less users are indistinguishable.
            if (input.Assignee.UserId is not { } assigneeId || !await access.CanUserAccessAsync(task.ProjectId, assigneeId, ct))
            {
                return Result.Failure(TaskErrors.AssigneeNotAccessible);
            }

            if (task.Assignee is null)
            {
                // DECISION: a first assignment has nothing to carry a branch or a note (TaskItem.Assign takes only the
                // assignee), so workingBranch / contextNote are ignored there.
                return task.Assign(input.Assignee, user.Actor, now);
            }

            if (task.Assignee == input.Assignee)
            {
                return Result.Failure(TaskErrors.SameAssignee);
            }

            BranchName? branch = null;
            if (input.WorkingBranch is not null)
            {
                var parsed = BranchName.Create(input.WorkingBranch);
                if (parsed.IsFailure)
                {
                    return Result.Failure(parsed.Error);
                }

                branch = parsed.Value;
            }

            return task.Reassign(input.Assignee, user.Actor, input.ContextNote, instruction: null, branch, now);
        }, ct);

    private Task<Result<TaskDetailReadModel>> RunAsync(
        TaskItemId taskId, long expectedVersion, CommandUser user, Func<GuardedTask, Result> command, CancellationToken ct) =>
        RunAsync(taskId, expectedVersion, user, g => Task.FromResult(command(g)), ct);

    private async Task<Result<TaskDetailReadModel>> RunAsync(
        TaskItemId taskId, long expectedVersion, CommandUser user, Func<GuardedTask, Task<Result>> command, CancellationToken ct)
    {
        var loaded = await guard.LoadAsync(taskId, expectedVersion, ct);
        if (loaded.IsFailure)
        {
            return Result.Failure<TaskDetailReadModel>(loaded.Error);
        }

        var applied = await command(loaded.Value);
        if (applied.IsFailure)
        {
            return Result.Failure<TaskDetailReadModel>(applied.Error);
        }

        await tasks.UpdateAsync(loaded.Value.Task, ct);

        var saved = await guard.SaveAsync(loaded.Value, expectedVersion, ct);
        return saved.IsFailure ? Result.Failure<TaskDetailReadModel>(saved.Error) : await ReadAsync(taskId, user, ct);
    }

    private async Task<Result<TaskDetailReadModel>> ReadAsync(TaskItemId taskId, CommandUser user, CancellationToken ct)
    {
        var model = await readStore.GetAsync(taskId.Value, user.UserId.Value, user.IsAdmin, ct);
        return model is null ? Result.Failure<TaskDetailReadModel>(TaskErrors.NotFound) : Result.Success(model);
    }
}
