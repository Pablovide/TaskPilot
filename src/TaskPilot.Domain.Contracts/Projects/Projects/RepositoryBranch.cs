using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Projects.Projects;

/// <summary>
/// One remote branch as the Worker saw it at the end of a successful sync (3.5b C7). The Api lists branches from this snapshot
/// because it cannot read the clone.
/// </summary>
public sealed record RepositoryBranch(BranchName Name, CommitSha HeadCommit, DateTimeOffset LastCommitAt);
