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
}
