using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Projects.Repositories;

/// <summary>Result of a successful sync: the head of the default branch, the clone size and the remote branches.</summary>
public sealed record RepositorySyncOutcome(CommitSha HeadCommit, long SizeBytes, IReadOnlyList<RepositoryBranch> Branches);
