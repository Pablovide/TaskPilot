using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Identity.Teams;

public interface ITeamRepository
{
    Task<Team?> GetByIdAsync(TeamId id, CancellationToken cancellationToken = default);

    Task AddAsync(Team team, CancellationToken cancellationToken = default);

    Task<bool> ExistsByNameAsync(TeamName name, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TeamId>> GetTeamIdsForUserAsync(UserId userId, CancellationToken cancellationToken = default);

    Task UpdateAsync(Team team, CancellationToken cancellationToken = default);

    Task RemoveAsync(Team team, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Team>> GetByUserAsync(UserId userId, CancellationToken cancellationToken = default);
}
