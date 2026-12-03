using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Agents.Runs;

public interface IAgentRunRepository
{
    Task<AgentRun?> GetByIdAsync(AgentRunId id, CancellationToken cancellationToken = default);

    Task AddAsync(AgentRun run, CancellationToken cancellationToken = default);

    Task UpdateAsync(AgentRun run, CancellationToken cancellationToken = default);

    Task RemoveAsync(AgentRun run, CancellationToken cancellationToken = default);

    /// <summary>Gets the runs of a task that are still Queued or Running.</summary>
    Task<IReadOnlyList<AgentRun>> GetActiveByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default);

    /// <summary>Gets every run of a task, newest first.</summary>
    Task<IReadOnlyList<AgentRun>> GetByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets at most <paramref name="max"/> stale runs for the sweeper (R5, C6), tracked so the caller can change and save them:
    /// Queued runs with <c>QueuedAt &lt; queuedBefore</c> plus Running runs whose <c>coalesce(LastHeartbeatAt, StartedAt)</c> is
    /// before <paramref name="heartbeatBefore"/> (<see cref="AgentRunStaleness.Predicate"/>), oldest <c>QueuedAt</c> first.
    /// </summary>
    Task<IReadOnlyList<AgentRun>> GetStaleAsync(
        DateTimeOffset queuedBefore,
        DateTimeOffset heartbeatBefore,
        int max,
        CancellationToken cancellationToken = default);
}
