using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Agents.Refinement;

public interface IRefinementRoundRepository
{
    Task<RefinementRound?> GetByIdAsync(RefinementRoundId id, CancellationToken cancellationToken = default);

    Task AddAsync(RefinementRound round, CancellationToken cancellationToken = default);

    Task UpdateAsync(RefinementRound round, CancellationToken cancellationToken = default);

    Task RemoveAsync(RefinementRound round, CancellationToken cancellationToken = default);

    /// <summary>Counts the rounds of a task; the result feeds the existingRounds argument of RefinementRound.Create.</summary>
    Task<int> CountByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RefinementRound>> GetByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default);

    /// <summary>Gets the highest-numbered round of a task that is still Open, or null when there is none.</summary>
    Task<RefinementRound?> GetLatestOpenByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default);
}
