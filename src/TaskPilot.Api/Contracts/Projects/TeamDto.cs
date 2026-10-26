namespace TaskPilot.Api.Contracts.Projects;

/// <summary>A team with its members.</summary>
public sealed record TeamDto
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public required IReadOnlyList<TeamMemberDto> Members { get; init; }
}
