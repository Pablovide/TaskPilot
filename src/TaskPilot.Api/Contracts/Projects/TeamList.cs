namespace TaskPilot.Api.Contracts.Projects;

/// <summary>All teams.</summary>
public sealed record TeamList
{
    public required IReadOnlyList<TeamDto> Items { get; init; }
}
