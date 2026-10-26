namespace TaskPilot.Api.Contracts.Projects;

/// <summary>Grant of a project to a team.</summary>
public sealed record ProjectAccessDto
{
    public required Guid TeamId { get; init; }

    public required Guid GrantedBy { get; init; }

    public required DateTimeOffset GrantedAt { get; init; }
}
