namespace TaskPilot.Api.Contracts.Projects;

/// <summary>A user who can work on the project through a granted team. No email is exposed.</summary>
public sealed record ProjectMember
{
    public required Guid Id { get; init; }

    public required string DisplayName { get; init; }

    public required bool IsActive { get; init; }
}
