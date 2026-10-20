using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Projects.Projects;

public interface IProjectRepository
{
    Task<Project?> GetByIdAsync(ProjectId id, CancellationToken cancellationToken = default);

    Task AddAsync(Project project, CancellationToken cancellationToken = default);

    Task<bool> ExistsByKeyAsync(ProjectKey key, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Project>> GetAccessibleToTeamsAsync(
        IReadOnlyCollection<TeamId> teamIds, CancellationToken cancellationToken = default);

    Task UpdateAsync(Project project, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Project>> GetAccessibleToUserAsync(UserId userId, CancellationToken cancellationToken = default);
}
