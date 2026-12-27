using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Deliveries;

public interface IAgentDeliveryRepository
{
    Task<AgentDelivery?> GetByIdAsync(AgentDeliveryId id, CancellationToken cancellationToken = default);

    Task AddAsync(AgentDelivery delivery, CancellationToken cancellationToken = default);

    Task UpdateAsync(AgentDelivery delivery, CancellationToken cancellationToken = default);

    /// <summary>Gets the one delivery of a run, tracked; null when the run has none.</summary>
    Task<AgentDelivery?> GetByRunAsync(AgentRunId runId, CancellationToken cancellationToken = default);

    /// <summary>Gets every delivery of a task, newest first, not tracked (the run list).</summary>
    Task<IReadOnlyList<AgentDelivery>> GetByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default);

    /// <summary>Gets the newest delivery of a task, not tracked.</summary>
    Task<AgentDelivery?> GetLatestByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default);

    /// <summary>Gets the delivery with the newest <c>PushedAt</c> on a branch of a link, of any task, not tracked.</summary>
    Task<AgentDelivery?> GetLatestPushAsync(
        RepositoryLinkId repositoryLinkId, BranchName branch, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets at most <paramref name="max"/> stale deliveries for the sweep (<see cref="AgentDeliveryStaleness.Predicate"/>), the
    /// longest unchanged first, tracked so the caller can change and save them.
    /// </summary>
    Task<IReadOnlyList<AgentDelivery>> GetStaleAsync(
        DateTimeOffset changedBefore, int max, CancellationToken cancellationToken = default);
}
