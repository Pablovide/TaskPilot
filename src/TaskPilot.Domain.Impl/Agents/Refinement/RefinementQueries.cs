using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Projects;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Agents.Refinement;

public sealed class RefinementQueries(ProjectAccessGuard access, IRefinementRoundRepository rounds,
    IAgentRunRepository runs, IAiProviderConfigRepository providers, AnalystOptions options)
{
    public async Task<Result<RefinementRoundsReadModel>> ListAsync(TaskItemId taskId, CancellationToken ct = default)
    {
        var guarded = await access.GetTaskAsync(taskId, ct);
        if (guarded.IsFailure) return Result.Failure<RefinementRoundsReadModel>(guarded.Error);
        var task = guarded.Value.Task;
        var roundItems = (await rounds.GetByTaskAsync(taskId, ct)).OrderBy(r => r.RoundNumber).ToList();
        var used = roundItems.Count;
        var activeRuns = await runs.GetActiveByTaskAsync(taskId, ct);
        var active = activeRuns.Count == 0 ? null : activeRuns[0];
        var open = await rounds.GetLatestOpenByTaskAsync(taskId, ct);
        var maxReached = used >= options.MaxManualRounds || (open is null && !RefinementChain.CanOpenRound(
            RefinementChain.Count(roundItems, AgentRunTrigger.Normal), used, AgentRunTrigger.Normal, options));
        var config = await QueueCheck(guarded.Value.Project.Archived, task.Status, task.Blocked is not null, maxReached, open, active, ct);
        return Result.Success(new RefinementRoundsReadModel(roundItems,
            new AnalystAvailabilityReadModel(config is null, config?.Code, active?.Id.Value, used, options.MaxRounds)));
    }

    public async Task<Result<RefinementRound>> GetAsync(RefinementRoundId id, CancellationToken ct = default)
    {
        var round = await rounds.GetByIdAsync(id, ct);
        if (round is null) return Result.Failure<RefinementRound>(TaskErrors.NotFound);
        var guarded = await access.GetTaskAsync(round.TaskItemId, ct);
        return guarded.IsFailure ? Result.Failure<RefinementRound>(guarded.Error) : Result.Success(round);
    }

    private async Task<DomainError?> QueueCheck(bool archived, TaskStatus status, bool blocked, bool maxReached,
        RefinementRound? open, AgentRun? active, CancellationToken ct)
    {
        if (archived) return ProjectErrors.Archived;
        var provider = await providers.GetAsync(ct);
        if (provider is null) return AgentErrors.ProviderNotConfiguredConflict;
        if (maxReached) return RefinementErrors.MaxRoundsReached;
        if (open is not null && open.Questions.Any(q => !q.IsAnswered)) return RefinementErrors.QuestionsUnanswered;
        if (status != TaskStatus.Backlog || blocked) return TaskErrors.InvalidTransition;
        if (active is not null) return AgentErrors.RunAlreadyActive;
        return null;
    }
}
