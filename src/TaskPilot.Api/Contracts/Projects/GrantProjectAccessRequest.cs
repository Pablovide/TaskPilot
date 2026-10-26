namespace TaskPilot.Api.Contracts.Projects;

/// <summary>Body of GrantProjectAccess.</summary>
public sealed record GrantProjectAccessRequest
{
    public required Guid TeamId { get; init; }
}
