using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.Commands;
using TaskPilot.Domain.Tasks.Queries;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Agents.Handover;

/// <summary>
/// Every AssignTask path that involves the agent (P3, C12, C13, ADR 0127): the hand-over from a human to the agent, the first
/// assignment to the agent, and the way back from the agent to a human. A hand-over applies <c>Reassign</c> (after <c>Assign</c>
/// of the caller for a first assignment) and queues a Pipeline run in ONE unit of work, then publishes the run after commit like
/// <see cref="AnalystRunQueuer"/>. Nothing here writes to Git (a succeeded run may, ADR 0168); the instruction and the note are untrusted data for the agent.
/// </summary>
/// <remarks>
/// Order (C13): 404 (access) -> 412 (If-Match) -> 400 (request: instruction, context note, branch syntax,
/// <c>Agents.WorkingBranchIsDefault</c> with agent push; a human assignee's access) -> 409 in P3 order (<c>Projects.Archived</c>, <c>Agents.ProviderNotConfigured</c>, <c>Projects.RepositoryNotSynced</c>,
/// with agent push <c>Agents.DeliveryInProgress</c> and <c>Agents.DeliveredCommitNotSynced</c> (C6, ADR 0168),
/// <c>Tasks.AgentHandoverNotAllowed</c>, <c>Tasks.Blocked</c>, <c>Agents.RunAlreadyActive</c>) -> domain. Agent -> human:
/// 404 -> 412 -> 400 -> <c>Projects.Archived</c> -> <c>Tasks.AgentRunActive</c> -> domain.
/// </remarks>
public sealed class AgentHandoverService(
    ProjectAccessGuard access,
    IAgentRunRepository runs,
    ITaskItemRepository tasks,
    IAiProviderConfigRepository providers,
    IOptimisticUnitOfWork unitOfWork,
    ITaskReadStore readStore,
    IAgentRunDispatcher dispatcher,
    IAgentRunLog log,
    PipelineOptions options,
    NewRunDeliveryCheck deliveryCheck) : IAgentAssignment
{

    /// <summary>The Warning event when the run could not be published after commit (the sweeper re-publishes it).</summary>
    public const string PublishFailedEvent = "AgentRunPublishFailed";

    private static readonly TimeSpan PublishTimeout = TimeSpan.FromSeconds(10);

    public async Task<Result<AssignTaskResult>> AssignAsync(
        TaskItemId taskId,
        long expectedVersion,
        AssignTaskInput input,
        CommandUser user,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(user);

        // 404, then 412 (C13): the archived project is a 409 pre-check and comes after the request validation.
        var accessible = await access.GetTaskAsync(taskId, cancellationToken);
        if (accessible.IsFailure)
        {
            return Result.Failure<AssignTaskResult>(accessible.Error);
        }

        var (task, project) = accessible.Value;
        if (unitOfWork.GetLoadedVersion(task) != expectedVersion)
        {
            return Result.Failure<AssignTaskResult>(ConcurrencyErrors.PreconditionFailed);
        }

        return input.Assignee.IsAgent
            ? await HandOverAsync(task, project, expectedVersion, input, user, now, cancellationToken)
            : await BackToHumanAsync(task, project, expectedVersion, input, user, now, cancellationToken);
    }

    private async Task<Result<AssignTaskResult>> HandOverAsync(
        TaskItem task, Project project, long expectedVersion, AssignTaskInput input, CommandUser user, DateTimeOffset now,
        CancellationToken ct)
    {
        // 400: the request itself.
        var firstAssignment = task.Assignee is null;
        if (string.IsNullOrWhiteSpace(input.Instruction))
        {
            return Result.Failure<AssignTaskResult>(TaskErrors.InstructionRequired);
        }

        var branch = ParseBranch(input.WorkingBranch);
        if (branch.IsFailure)
        {
            return Result.Failure<AssignTaskResult>(branch.Error);
        }

        // The same branch that Reassign will use.
        var workingBranch = branch.Value ?? task.WorkingBranch;
        var branchAllowed = AgentDeliveryRules.CheckBranch(project.RepositoryLink, workingBranch);
        if (branchAllowed.IsFailure)
        {
            return Result.Failure<AssignTaskResult>(branchAllowed.Error);
        }

        // 409: the P3 pre-checks, in order.
        if (project.Archived)
        {
            return Result.Failure<AssignTaskResult>(ProjectErrors.Archived);
        }

        var provider = await providers.GetAsync(ct);
        if (provider is null)
        {
            return Result.Failure<AssignTaskResult>(AgentErrors.ProviderNotConfiguredConflict);
        }

        // C13: read from the project's link (not the clone): one sync has succeeded. The state of a later sync does not count,
        // because every move to Done queues one. A clone that is gone all the same fails the run, not the hand-over (ADR 0160).
        if (project.RepositoryLink is not { HasSuccessfulSync: true })
        {
            return Result.Failure<AssignTaskResult>(ProjectErrors.RepositoryNotSynced);
        }

        var deliveryDone = await deliveryCheck.CheckAsync(project.RepositoryLink, task.Id, workingBranch, now, ct);
        if (deliveryDone.IsFailure)
        {
            return Result.Failure<AssignTaskResult>(deliveryDone.Error);
        }

        if (task.Status is not (TaskStatus.ToDo or TaskStatus.Doing))
        {
            return Result.Failure<AssignTaskResult>(TaskErrors.AgentHandoverNotAllowed);
        }

        if (task.Blocked is not null)
        {
            return Result.Failure<AssignTaskResult>(TaskErrors.Blocked);
        }

        if ((await runs.GetActiveByTaskAsync(task.Id, ct)).Count > 0)
        {
            return Result.Failure<AssignTaskResult>(AgentErrors.RunAlreadyActive);
        }

        // Domain: Assign (first assignment, DECISION P3: the caller, so the timeline shows Assigned then AgentHandover) + Reassign.
        if (firstAssignment)
        {
            var assigned = task.Assign(user.Actor, user.Actor, now);
            if (assigned.IsFailure)
            {
                return Result.Failure<AssignTaskResult>(assigned.Error);
            }
        }

        var reassigned = task.Reassign(input.Assignee, user.Actor, input.ContextNote, input.Instruction, branch.Value, now);
        if (reassigned.IsFailure)
        {
            return Result.Failure<AssignTaskResult>(reassigned.Error);
        }

        var limits = RunLimits.Create(profile: options.Profile);
        if (limits.IsFailure)
        {
            return Result.Failure<AssignTaskResult>(limits.Error);
        }

        var queued = AgentRun.Queue(task.Id, AgentRunKind.Pipeline, provider.MaxTokensPerRun, limits.Value, user.Actor, now);
        if (queued.IsFailure)
        {
            return Result.Failure<AssignTaskResult>(queued.Error);
        }

        var run = queued.Value;
        await runs.AddAsync(run, ct);
        await tasks.UpdateAsync(task, ct);

        var saved = await unitOfWork.SaveChangesAsync(task, expectedVersion, ct);
        if (saved.IsFailure)
        {
            return Result.Failure<AssignTaskResult>(await SaveErrorAsync(task.Id, saved.Error, ct));
        }

        await PublishAsync(run);
        return await ReadAsync(task.Id, user, run, ct);
    }

    private async Task<Result<AssignTaskResult>> BackToHumanAsync(
        TaskItem task, Project project, long expectedVersion, AssignTaskInput input, CommandUser user, DateTimeOffset now,
        CancellationToken ct)
    {
        // 400: the human must reach the project (A6), the note is required for a reassignment, the branch must parse.
        if (input.Assignee.UserId is not { } assigneeId || !await access.CanUserAccessAsync(task.ProjectId, assigneeId, ct))
        {
            return Result.Failure<AssignTaskResult>(TaskErrors.AssigneeNotAccessible);
        }

        var branch = ParseBranch(input.WorkingBranch);
        if (branch.IsFailure)
        {
            return Result.Failure<AssignTaskResult>(branch.Error);
        }

        if (project.Archived)
        {
            return Result.Failure<AssignTaskResult>(ProjectErrors.Archived);
        }

        // P3 (Pablo's decision): never cancel a run implicitly; the human cancels it first.
        if ((await runs.GetActiveByTaskAsync(task.Id, ct)).Count > 0)
        {
            return Result.Failure<AssignTaskResult>(TaskErrors.AgentRunActive);
        }

        var reassigned = task.Reassign(input.Assignee, user.Actor, input.ContextNote, instruction: null, branch.Value, now);
        if (reassigned.IsFailure)
        {
            return Result.Failure<AssignTaskResult>(reassigned.Error);
        }

        await tasks.UpdateAsync(task, ct);
        var saved = await unitOfWork.SaveChangesAsync(task, expectedVersion, ct);
        return saved.IsFailure
            ? Result.Failure<AssignTaskResult>(saved.Error)
            : await ReadAsync(task.Id, user, run: null, ct);
    }

    private static Result<BranchName?> ParseBranch(string? text)
    {
        if (text is null)
        {
            return Result.Success<BranchName?>(null);
        }

        var parsed = BranchName.Create(text);
        return parsed.IsFailure ? Result.Failure<BranchName?>(parsed.Error) : Result.Success<BranchName?>(parsed.Value);
    }

    // DECISION (C12): the filtered unique index on the active run (ADR 0044) and the task's row version both surface as
    // PreconditionFailed. After discarding the failed attempt, an active run in the store means another request queued one first
    // (409 Agents.RunAlreadyActive, as 3.6 maps the race); otherwise it was the task version (412). Rejected: always 409, which
    // would hide a concurrent task edit behind the wrong code.
    private async Task<DomainError> SaveErrorAsync(TaskItemId taskId, DomainError error, CancellationToken ct)
    {
        if (error != ConcurrencyErrors.PreconditionFailed)
        {
            return error;
        }

        unitOfWork.DiscardChanges();
        return (await runs.GetActiveByTaskAsync(taskId, ct)).Count > 0 ? AgentErrors.RunAlreadyActive : error;
    }

    private async Task PublishAsync(AgentRun run)
    {
        try
        {
            await dispatcher.DispatchAsync(run.Id, 0, CancellationToken.None).WaitAsync(PublishTimeout, CancellationToken.None);
        }
        catch (Exception)
        {
            // The run is committed and Queued: the 3.6 sweeper re-publishes stale Queued runs.
            log.Warning(PublishFailedEvent, run.Id, "sweeper-recovery");
        }
    }

    private async Task<Result<AssignTaskResult>> ReadAsync(TaskItemId taskId, CommandUser user, AgentRun? run, CancellationToken ct)
    {
        var model = await readStore.GetAsync(taskId.Value, user.UserId.Value, user.IsAdmin, ct);
        return model is null
            ? Result.Failure<AssignTaskResult>(TaskErrors.NotFound)
            : Result.Success(new AssignTaskResult(model, run));
    }
}
