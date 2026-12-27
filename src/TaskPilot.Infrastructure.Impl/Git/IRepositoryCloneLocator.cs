using System.Diagnostics.CodeAnalysis;
using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Infrastructure.Git;

/// <summary>
/// Where the clone of a link is on this machine (3.5b C8). Implemented by the clone store and read by the context provider.
/// Internal on purpose: a clone path never crosses a Domain port and the Api cannot reach it.
/// </summary>
internal interface IRepositoryCloneLocator
{
    /// <summary>False when there is no clone of this link.</summary>
    bool TryGetClonePath(ProjectId projectId, RepositoryLinkId linkId, [MaybeNullWhen(false)] out string path);

    /// <summary>
    /// The clone that the last sync with new commits replaced. A pipeline run that started on it still reads its base commit there
    /// (ADR 0107, amended by ADR 0160). False when there is none.
    /// </summary>
    bool TryGetPreviousClonePath(ProjectId projectId, RepositoryLinkId linkId, [MaybeNullWhen(false)] out string path);
}
