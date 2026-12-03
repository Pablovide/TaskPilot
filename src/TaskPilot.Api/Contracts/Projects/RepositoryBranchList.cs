namespace TaskPilot.Api.Contracts.Projects;

/// <summary>Branches of the linked repository: the default branch first, then newest commit first.</summary>
public sealed record RepositoryBranchList
{
    public required IReadOnlyList<RepositoryBranchDto> Items { get; init; }
}
