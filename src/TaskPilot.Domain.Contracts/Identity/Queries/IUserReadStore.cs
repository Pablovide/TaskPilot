using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Identity.Queries;

/// <summary>Read port for the administrator user list and detail.</summary>
public interface IUserReadStore
{
    /// <summary>Users ordered by creation time then id, at most <paramref name="take"/> rows after <paramref name="skip"/>.</summary>
    Task<IReadOnlyList<UserReadModel>> ListAsync(Role? role, bool? isActive, int skip, int take, CancellationToken cancellationToken);

    /// <summary>The user, or <c>null</c> when it does not exist.</summary>
    Task<UserReadModel?> GetAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The teams the user belongs to, ordered by name (empty when none or when the user does not exist).</summary>
    Task<IReadOnlyList<UserTeamReadModel>> ListTeamsAsync(Guid userId, CancellationToken cancellationToken);
}
