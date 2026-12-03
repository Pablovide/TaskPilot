using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Projects.Repositories;

/// <summary>The Worker's read-only clones (3.5b G5, C8). Nothing behind this port ever writes to a remote.</summary>
public interface IRepositoryCloneStore
{
    /// <summary>
    /// Clones or fetches the target. A business failure is a failed result made by <c>RepositorySyncFailures.ToError</c>;
    /// infrastructure problems (and cancellation by the caller) throw.
    /// </summary>
    Task<Result<RepositorySyncOutcome>> SyncAsync(RepositorySyncTarget target, CancellationToken cancellationToken);

    /// <summary>Removes the clone of a link. Succeeds when there is none.</summary>
    Task DeleteAsync(ProjectId projectId, RepositoryLinkId repositoryLinkId, CancellationToken cancellationToken);
}
