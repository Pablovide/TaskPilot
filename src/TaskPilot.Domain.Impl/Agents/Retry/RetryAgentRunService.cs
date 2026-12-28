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
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Agents.Retry;

/// <summary>
/// The manual pipeline retry (F4, C10, ADR 0141): a fresh run for the task of a failed, escalated or cancelled Pipeline run. The
/// agent's own block is cleared, the optional instruction becomes a human memory note and the run is queued in ONE unit of work;
/// it is published after commit like the hand-over. The instruction is untrusted data for the agent.
/// </summary>
/// <remarks>
/// Order (C10): 404 -> 400 (instruction) -> <c>Projects.Archived</c> -> <c>Agents.RunNotRetryable</c> ->
/// <c>Tasks.AgentNotAssigned</c> -> <c>Agents.ProviderNotConfigured</c> -> <c>Projects.RepositoryNotSynced</c> ->
/// with agent push <c>Agents.WorkingBranchIsDefault</c> (400), <c>Agents.DeliveryInProgress</c> and
/// <c>Agents.DeliveredCommitNotSynced</c> (C6, ADR 0168) ->
/// <c>Tasks.InvalidTransition</c> -> <c>Tasks.Blocked</c> -> <c>Agents.RunAlreadyActive</c>.
/// </remarks>
public sealed class RetryAgentRunService(
    ProjectAccessGuard access,
    IAgentRunRepository runs,
    ITaskItemRepository tasks,
    IAiProviderConfigRepository providers,
    IOptimisticUnitOfWork unitOfWork,
    IAgentRunDispatcher dispatcher,
    IAgentRunLog log,
    PipelineOptions options,
    NewRunDeliveryCheck deliveryCheck)
{
    public const int InstructionMaxLength = 4000;

    public const string InstructionPrefix = "Retry instruction: ";

    /// <summary>The Warning event when the run could not be published after commit (the sweeper re-publishes it).</summary>
    public const string PublishFailedEvent = "AgentRunPublishFailed";

    /// <summary>How many times a retry that lost a write race is re-checked and re-applied (no If-Match, as CancelAgentRun).</summary>
    public const int SaveAttempts = 3;

    private static readonly TimeSpan PublishTimeout = TimeSpan.FromSeconds(10);

    public static DomainError InstructionTooLong { get; } = DomainError.Validation(
        "Validation.Failed", "The additional instruction can have at most 4000 characters.");

    public async Task<Result<AgentRun>> RetryAsync(
        AgentRunId runId, string? additionalInstruction, UserId userId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            var queued = await QueueAsync(runId, additionalInstruction, userId, now, cancellationToken);
            if (queued.IsFailure)
            {
                return queued;
            }

            var saved = await unitOfWork.SaveCheckedAsync(cancellationToken);
            if (saved.IsSuccess)
            {
                await PublishAsync(queued.Value);
                return queued;
            }

            // The task row or the active-run index changed meanwhile: the pre-checks of the next pass name the reason.
            unitOfWork.DiscardChanges();
            if (saved.Error.Code != ConcurrencyErrors.PreconditionFailed.Code || attempt == SaveAttempts)
            {
                return Result.Failure<AgentRun>(saved.Error);
            }
        }
    }

    private async Task<Result<AgentRun>> QueueAsync(
        AgentRunId runId, string? additionalInstruction, UserId userId, DateTimeOffset now, CancellationToken ct)
    {
        var previous = await runs.GetByIdAsync(runId, ct);
        if (previous is null)
        {
            return Fail(TaskErrors.NotFound);
        }

        var accessible = await access.GetTaskAsync(previous.TaskItemId, ct);
        if (accessible.IsFailure)
        {
            return Fail(accessible.Error);
        }

        var (task, project) = accessible.Value;
        var instruction = additionalInstruction?.Trim();
        if (instruction?.Length > InstructionMaxLength)
        {
            return Fail(InstructionTooLong);
        }

        if (project.Archived)
        {
            return Fail(ProjectErrors.Archived);
        }

        var history = await runs.GetByTaskAsync(task.Id, ct);
        if (previous.Kind != AgentRunKind.Pipeline
            || previous.Status is not (AgentRunStatus.Failed or AgentRunStatus.Escalated or AgentRunStatus.Cancelled)
            || history.Any(r => r.Id != previous.Id && r.QueuedAt >= previous.QueuedAt))
        {
            return Fail(AgentErrors.RunNotRetryable);
        }

        if (task.Assignee is not { IsAgent: true })
        {
            return Fail(TaskErrors.AgentNotAssigned);
        }

        var provider = await providers.GetAsync(ct);
        if (provider is null)
        {
            return Fail(AgentErrors.ProviderNotConfiguredConflict);
        }

        if (project.RepositoryLink is not { HasSuccessfulSync: true })
        {
            return Fail(ProjectErrors.RepositoryNotSynced);
        }

        var branchAllowed = AgentDeliveryRules.CheckBranch(project.RepositoryLink, task.WorkingBranch);
        if (branchAllowed.IsFailure)
        {
            return Fail(branchAllowed.Error);
        }

        var deliveryDone = await deliveryCheck.CheckAsync(project.RepositoryLink, task.Id, task.WorkingBranch, now, ct);
        if (deliveryDone.IsFailure)
        {
            return Fail(deliveryDone.Error);
        }

        if (task.Status is not (TaskStatus.ToDo or TaskStatus.Doing or TaskStatus.Review))
        {
            return Fail(TaskErrors.InvalidTransition);
        }

        if (task.Blocked is { SetByAgent: false })
        {
            return Fail(TaskErrors.Blocked);
        }

        if ((await runs.GetActiveByTaskAsync(task.Id, ct)).Count > 0)
        {
            return Fail(AgentErrors.RunAlreadyActive);
        }

        var actor = Actor.Human(userId);
        var changed = false;
        if (task.Blocked is not null)
        {
            var cleared = task.ClearBlock(actor, now);
            if (cleared.IsFailure)
            {
                return Fail(cleared.Error);
            }

            changed = true;
        }

        if (!string.IsNullOrEmpty(instruction))
        {
            // DECISION: the prefix plus a 4000-character instruction exceeds the summary limit; the end is cut. Rejected: a lower
            // limit than the contract's.
            var body = InstructionPrefix + instruction;
            var added = task.AddSummary(
                actor, body.Length <= TaskSummary.BodyMaxLength ? body : body[..TaskSummary.BodyMaxLength], SummaryOutcome.Partial, now);
            if (added.IsFailure)
            {
                return Fail(added.Error);
            }

            changed = true;
        }

        var limits = RunLimits.Create(profile: options.Profile);
        if (limits.IsFailure)
        {
            return Fail(limits.Error);
        }

        var queued = AgentRun.Queue(
            task.Id, AgentRunKind.Pipeline, provider.MaxTokensPerRun, limits.Value, actor, now, AgentRunTrigger.Retry, previous.Id);
        if (queued.IsFailure)
        {
            return queued;
        }

        await runs.AddAsync(queued.Value, ct);
        if (changed)
        {
            await tasks.UpdateAsync(task, ct);
        }

        return queued;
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

    private static Result<AgentRun> Fail(DomainError error) => Result.Failure<AgentRun>(error);
}
