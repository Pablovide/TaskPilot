using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Agents.Refinement;

public interface IRefinementRoundRepository
{
    Task<RefinementRound?> GetByIdAsync(RefinementRoundId id, CancellationToken cancellationToken = default);

    Task AddAsync(RefinementRound round, CancellationToken cancellationToken = default);

    /// <summary>Counts the rounds of a task; the result feeds the existingRounds argument of RefinementRound.Create.</summary>
    Task<int> CountByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RefinementRound>> GetByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default);
}
