using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Projects.Repositories;

/// <summary>Result of a successful sync: the head of the default branch, the clone size and the remote branches.</summary>
public sealed record RepositorySyncOutcome(CommitSha HeadCommit, long SizeBytes, IReadOnlyList<RepositoryBranch> Branches)
{
    /// <summary>The branch that HEAD of the remote names; null when the remote did not say it or no sync has read it yet (SA-2).</summary>
    public BranchName? RemoteDefaultBranch { get; init; }
}
