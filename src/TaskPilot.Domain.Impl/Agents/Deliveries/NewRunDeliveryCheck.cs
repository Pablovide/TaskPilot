using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// The 409 checks that the hand-over and the run retry share (C6): it loads what <see cref="AgentDeliveryRules.CheckNewRun"/>
/// needs. Without agent push it reads nothing and refuses nothing.
/// </summary>
public sealed class NewRunDeliveryCheck(IAgentDeliveryRepository deliveries, AgentDeliveryTiming timing)
{
    /// <param name="link">The project's link.</param>
    /// <param name="taskId">The task that gets the run.</param>
    /// <param name="workingBranch">The branch of the new run; null passes, the domain refuses a task without a branch.</param>
    /// <param name="now">The current time.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    public async Task<Result> CheckAsync(
        RepositoryLink? link, TaskItemId taskId, BranchName? workingBranch, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (link is not { AllowAgentPush: true } || workingBranch is null)
        {
            return Result.Success();
        }

        var latestOfTask = await deliveries.GetLatestByTaskAsync(taskId, cancellationToken);
        var latestPush = await deliveries.GetLatestPushAsync(link.Id, workingBranch, cancellationToken);
        return AgentDeliveryRules.CheckNewRun(link, workingBranch, latestOfTask, latestPush, now, timing.StaleAfter);
    }
}
