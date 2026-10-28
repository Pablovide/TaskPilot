using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Projects.Queries;

public sealed class ProjectQueries(IProjectReadStore store)
{
    public Task<IReadOnlyList<ProjectReadModel>> ListAsync(Guid userId, Role role, bool includeArchived,
        CancellationToken cancellationToken = default) => store.ListForUserAsync(userId, role, includeArchived, cancellationToken);

    // DECISION: projects are not cursor-paged because R9 enumerates paginated resources and the accepted project contract has no paging parameters.
}
