using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Llm;

/// <summary>
/// Read-only access to whole files of a project's clone at one commit, for the pipeline's Implementer and Reviewer (P7, C11,
/// ADR 0126). Provider neutral; implemented in Infrastructure over the clone store and registered in the Worker only. It never
/// fetches, checks out, writes or applies anything (ADR 0009). Paths are repository-relative with '/' separators; file content is
/// repository data, untrusted, and goes into a prompt only delimited and escaped.
/// </summary>
public interface IRepositoryFileReader
{
    /// <summary>
    /// The commit a pipeline run reads at: the head of <paramref name="workingBranch"/> when the clone has that branch, otherwise
    /// the head of the default branch. Fails with <c>Projects.RepositoryNotSynced</c> when the project has no successfully synced
    /// clone.
    /// </summary>
    Task<Result<RepositoryBase>> ResolveBaseAsync(ProjectId project, BranchName? workingBranch, CancellationToken cancellationToken);

    /// <summary>
    /// Reads <paramref name="paths"/> at <paramref name="commit"/>, one <see cref="RepositoryFileState"/> per path in the same order.
    /// Excluded paths (the context provider's exclusion list: secrets, vendored, binaries), invalid paths, binary and oversized
    /// blobs (more than <paramref name="maxBytesPerFile"/> bytes) come back without content and with the matching
    /// <see cref="FileStatus"/>. Fails with <c>Projects.RepositoryNotSynced</c> when the clone or the commit is gone.
    /// </summary>
    Task<Result<IReadOnlyList<RepositoryFileState>>> ReadAsync(
        ProjectId project,
        string commit,
        IReadOnlyList<string> paths,
        int maxBytesPerFile,
        CancellationToken cancellationToken);
}
