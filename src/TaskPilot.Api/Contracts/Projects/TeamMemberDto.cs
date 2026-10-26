namespace TaskPilot.Api.Contracts.Projects;

/// <summary>A user in a team.</summary>
public sealed record TeamMemberDto
{
    public required Guid UserId { get; init; }

    public required DateTimeOffset JoinedAt { get; init; }
}
