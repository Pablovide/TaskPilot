namespace TaskPilot.Api.Contracts.Projects;

/// <summary>A remote branch as of the last successful sync.</summary>
public sealed record RepositoryBranchDto
{
    public required string Name { get; init; }

    public required string HeadCommit { get; init; }

    public required DateTimeOffset LastCommitAt { get; init; }

    public required bool IsDefault { get; init; }
}
