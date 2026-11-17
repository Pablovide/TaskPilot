namespace TaskPilot.Domain.Identity.Teams.Queries;

public interface ITeamReadStore
{
    /// <summary>All teams for an administrator, otherwise only the teams the user belongs to; ordered by name.</summary>
    Task<IReadOnlyList<TeamReadModel>> ListForUserAsync(Guid userId, bool isAdmin, CancellationToken cancellationToken);

    /// <summary>The team when visible to the user (same rule as the list); null when missing or not visible.</summary>
    Task<TeamReadModel?> GetAsync(Guid teamId, Guid userId, bool isAdmin, CancellationToken cancellationToken);
}
