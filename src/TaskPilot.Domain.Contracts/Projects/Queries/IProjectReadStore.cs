using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Projects.Queries;

public interface IProjectReadStore
{
    Task<IReadOnlyList<ProjectReadModel>> ListForUserAsync(Guid userId, Role role, bool includeArchived, CancellationToken cancellationToken);

    /// <summary>One project with the same derived fields as the list; null when missing or not visible to the user.</summary>
    Task<ProjectReadModel?> GetAsync(Guid projectId, Guid userId, Role role, CancellationToken cancellationToken);

    /// <summary>Whether a team with this id exists (the grant target must; kept here so Projects does not depend on the Identity ports).</summary>
    Task<bool> TeamExistsAsync(Guid teamId, CancellationToken cancellationToken);

    /// <summary>The access grants of a project, ordered by grant date then team id.</summary>
    Task<IReadOnlyList<ProjectAccessReadModel>> ListAccessAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>
    /// The distinct users of the teams granted on the project, ordered by display name then id (skip/take for the cursor).
    /// </summary>
    Task<IReadOnlyList<ProjectMemberReadModel>> ListMembersAsync(Guid projectId, int skip, int take, CancellationToken cancellationToken);
}
