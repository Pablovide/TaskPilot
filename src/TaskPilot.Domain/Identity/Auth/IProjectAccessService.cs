using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Identity.Auth;

/// <summary>Project membership check for the current user (ADR 0033: no access and missing are indistinguishable).</summary>
public interface IProjectAccessService
{
    Task<bool> CanAccessAsync(ProjectId projectId, CancellationToken cancellationToken = default);

    /// <summary>Loads the project when the current user may see it, otherwise <see cref="AuthErrors.ProjectNotFound"/>.</summary>
    Task<Result<Project>> GetAccessibleAsync(ProjectId projectId, CancellationToken cancellationToken = default);
}
