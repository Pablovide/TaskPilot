namespace TaskPilot.Api.Contracts.Projects;

/// <summary>Projects visible to the caller.</summary>
public sealed record ProjectList
{
    public required IReadOnlyList<ProjectDto> Items { get; init; }
}
