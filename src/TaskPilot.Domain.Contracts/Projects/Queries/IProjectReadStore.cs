using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Projects.Queries;

public interface IProjectReadStore
{
    Task<IReadOnlyList<ProjectReadModel>> ListForUserAsync(Guid userId, Role role, bool includeArchived, CancellationToken cancellationToken);
}
