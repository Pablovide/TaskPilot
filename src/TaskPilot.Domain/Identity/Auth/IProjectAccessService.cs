using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Identity.Auth;

/// <summary>
/// Project membership check for the current user. Missing project and no access are indistinguishable (ADR 0033), so
/// callers answer both with <see cref="AuthErrors.ProjectNotFound"/>.
/// </summary>
public interface IProjectAccessService
{
    Task<bool> CanAccessAsync(ProjectId projectId, CancellationToken cancellationToken = default);
}
