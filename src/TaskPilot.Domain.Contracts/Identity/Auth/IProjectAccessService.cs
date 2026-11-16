using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Identity.Auth;

/// <summary>
/// Project membership check for the current user. Missing project and no access are indistinguishable (ADR 0033), so
/// callers answer both with <see cref="AuthErrors.ProjectNotFound"/>.
/// </summary>
public interface IProjectAccessService
{
    Task<bool> CanAccessAsync(ProjectId projectId, CancellationToken cancellationToken = default);

    /// <summary>Same rule as <see cref="CanAccessAsync"/> for another user (admin sees all, a member needs a team grant).</summary>
    /// <remarks>DECISION: the user's role is read from the user record, never taken from the caller.</remarks>
    Task<bool> CanUserAccessAsync(ProjectId projectId, UserId userId, CancellationToken cancellationToken = default);
}
