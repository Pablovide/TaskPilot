namespace TaskPilot.Api.Contracts.Projects;

/// <summary>Teams with access to a project.</summary>
public sealed record ProjectAccessList
{
    public required IReadOnlyList<ProjectAccessDto> Items { get; init; }
}
