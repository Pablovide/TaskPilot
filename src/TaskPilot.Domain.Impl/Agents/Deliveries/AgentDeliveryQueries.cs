using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// The deliveries that the run responses show (G7). It checks no access: call it only with a run or a task that
/// <see cref="AgentRunQueries"/> has already answered for the current user.
/// </summary>
public sealed class AgentDeliveryQueries(IAgentDeliveryRepository deliveries)
{
    public async Task<AgentDelivery?> GetForRunAsync(AgentRun run, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);

        // Only a succeeded pipeline run can have one, and this is a polling target.
        return run is { Kind: AgentRunKind.Pipeline, Status: AgentRunStatus.Succeeded }
            ? await deliveries.GetByRunAsync(run.Id, cancellationToken)
            : null;
    }

    /// <summary>Every delivery of a task by run, in one query.</summary>
    public async Task<IReadOnlyDictionary<AgentRunId, AgentDelivery>> GetForTaskAsync(
        TaskItemId taskId, CancellationToken cancellationToken = default) =>
        (await deliveries.GetByTaskAsync(taskId, cancellationToken)).ToDictionary(d => d.AgentRunId);
}
