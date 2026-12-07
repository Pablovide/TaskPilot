using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Agents.Runs;

/// <summary>
/// Shared C11 pre-check, queue, commit and after-commit publication path; the only place an Analyst run is queued. A manual
/// retry (ADR 0139) has its own pre-check order and supersedes an open round in the same unit of work.
/// </summary>
public sealed class AnalystRunQueuer(
    ProjectAccessGuard access,
    IRefinementRoundRepository rounds,
    IAgentRunRepository runs,
    IAiProviderConfigRepository providers,
    IOptimisticUnitOfWork unitOfWork,
    IAgentRunDispatcher dispatcher,
    IAgentRunLog log,
    AnalystOptions options)
{
    public Task<Result<AgentRun>> QueueAsync(TaskItemId taskId, UserId userId, DateTimeOffset now,
        CancellationToken cancellationToken = default) =>
        QueueAsync(taskId, userId, AgentRunTrigger.Normal, now, cancellationToken);

    public async Task<Result<AgentRun>> QueueAsync(TaskItemId taskId, UserId userId, AgentRunTrigger mode, DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var taskResult = await access.GetTaskAsync(taskId, cancellationToken);
        if (taskResult.IsFailure) return Result.Failure<AgentRun>(taskResult.Error);
        var (task, project) = taskResult.Value;
        if (project.Archived) return Result.Failure<AgentRun>(ProjectErrors.Archived);

        var provider = await providers.GetAsync(cancellationToken);
        if (provider is null) return Result.Failure<AgentRun>(AgentErrors.ProviderNotConfiguredConflict);
        var taskRounds = await rounds.GetByTaskAsync(taskId, cancellationToken);
        var open = await rounds.GetLatestOpenByTaskAsync(taskId, cancellationToken);
        // DECISION (ADR 0139): a retry of a task without rounds is a normal queue (there is nothing to retry).
        var trigger = taskRounds.Count == 0 ? AgentRunTrigger.Normal : mode;
        var retry = trigger == AgentRunTrigger.Retry;
        var mayOpen = RefinementChain.CanOpenRound(
            RefinementChain.Count(taskRounds, trigger), taskRounds.Count, trigger, options);
        if (!retry)
        {
            // The total cap refuses every queue (C9); the chain cap only a queue that would open a round, so the answered last
            // round of a chain can still be evaluated.
            if (taskRounds.Count >= options.MaxManualRounds || (open is null && !mayOpen)) return Result.Failure<AgentRun>(RefinementErrors.MaxRoundsReached);
            if (open is not null && open.Questions.Any(q => !q.IsAnswered))
                return Result.Failure<AgentRun>(RefinementErrors.QuestionsUnanswered);
        }

        if (task.Status != TaskStatus.Backlog || task.Blocked is not null)
            return Result.Failure<AgentRun>(TaskErrors.InvalidTransition);
        if ((await runs.GetActiveByTaskAsync(taskId, cancellationToken)).Count > 0)
            return Result.Failure<AgentRun>(AgentErrors.RunAlreadyActive);
        if (retry && !mayOpen) return Result.Failure<AgentRun>(RefinementErrors.MaxRoundsReached);

        var retryOf = retry
            ? (await runs.GetByTaskAsync(taskId, cancellationToken)).FirstOrDefault(r => r.Kind == AgentRunKind.Analyst)?.Id
            : null;
        var queued = AgentRun.Queue(taskId, AgentRunKind.Analyst, provider.MaxTokensPerRun, RunLimits.Default,
            Actor.Human(userId), now, trigger, retryOf);
        if (queued.IsFailure) return queued;
        if (retry && open is not null)
        {
            var superseded = open.Supersede(now);
            if (superseded.IsFailure) return Result.Failure<AgentRun>(superseded.Error);
            await rounds.UpdateAsync(open, cancellationToken);
        }

        await runs.AddAsync(queued.Value, cancellationToken);
        var saved = await unitOfWork.SaveCheckedAsync(cancellationToken);
        if (saved.IsFailure)
            return Result.Failure<AgentRun>(saved.Error == ConcurrencyErrors.PreconditionFailed
                ? AgentErrors.RunAlreadyActive : saved.Error);

        try
        {
            await dispatcher.DispatchAsync(queued.Value.Id, 0, CancellationToken.None)
                .WaitAsync(TimeSpan.FromSeconds(10), CancellationToken.None);
        }
        catch (Exception)
        {
            log.Warning("AgentRunPublishFailed", queued.Value.Id, "sweeper-recovery");
        }

        return queued;
    }
}
