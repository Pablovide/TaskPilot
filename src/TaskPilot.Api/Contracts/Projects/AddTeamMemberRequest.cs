namespace TaskPilot.Api.Contracts.Projects;

/// <summary>Body of AddTeamMember.</summary>
public sealed record AddTeamMemberRequest
{
    public required Guid UserId { get; init; }
}
