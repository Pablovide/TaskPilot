using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Projects.Repositories;

/// <summary>
/// Which repository hosts this installation accepts (3.5b G2). Checked by the Api when a link is saved and again by the Worker
/// before each sync (C9), because the configured list can change.
/// </summary>
public interface IRepositoryUrlPolicy
{
    /// <summary>Success, or <c>Projects.RepositoryHostNotAllowed</c>.</summary>
    Result EnsureAllowed(RepositoryUrl url);
}
