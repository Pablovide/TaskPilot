using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>What the remote has for one branch.</summary>
/// <param name="Commit">The commit at its head; null when the branch does not exist.</param>
public sealed record RepositoryBranchHead(CommitSha? Commit)
{
    public bool Exists => Commit is not null;
}
