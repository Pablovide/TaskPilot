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

/// <summary>Shared C11 pre-check, queue, commit and after-commit publication path.</summary>
public sealed class AnalystRunQueuer(
    ProjectAccessGuard access,
    IRefinementRoundRepository rounds,
    IAgentRunRepository runs,
    IAiProviderConfigRepository providers,
    IOptimisticUnitOfWork unitOfWork,
    IAgentRunDispatcher dispatcher,
    AnalystOptions options)
{
    public async Task<Result<AgentRun>> QueueAsync(TaskItemId taskId, UserId userId, DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var taskResult = await access.GetTaskAsync(taskId, cancellationToken);
        if (taskResult.IsFailure) return Result.Failure<AgentRun>(taskResult.Error);
        var (task, project) = taskResult.Value;
        if (project.Archived) return Result.Failure<AgentRun>(ProjectErrors.Archived);

        var provider = await providers.GetAsync(cancellationToken);
        if (provider is null) return Result.Failure<AgentRun>(AgentErrors.ProviderNotConfiguredConflict);
        var count = await rounds.CountByTaskAsync(taskId, cancellationToken);
        if (count >= options.MaxRounds) return Result.Failure<AgentRun>(RefinementErrors.MaxRoundsReached);
        var open = await rounds.GetLatestOpenByTaskAsync(taskId, cancellationToken);
        if (open is not null && open.Questions.Any(q => !q.IsAnswered))
            return Result.Failure<AgentRun>(RefinementErrors.QuestionsUnanswered);
        if (task.Status != TaskStatus.Backlog || task.Blocked is not null)
            return Result.Failure<AgentRun>(TaskErrors.InvalidTransition);
        if ((await runs.GetActiveByTaskAsync(taskId, cancellationToken)).Count > 0)
            return Result.Failure<AgentRun>(AgentErrors.RunAlreadyActive);

        var queued = AgentRun.Queue(taskId, AgentRunKind.Analyst, provider.MaxTokensPerRun, RunLimits.Default,
            Actor.Human(userId), now);
        if (queued.IsFailure) return queued;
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
        catch (Exception exception)
        {
            System.Diagnostics.Trace.TraceWarning("Agent run {0} was committed but dispatch failed; sweep will recover it. {1}",
                queued.Value.Id, exception.GetType().Name);
        }

        return queued;
    }
}
