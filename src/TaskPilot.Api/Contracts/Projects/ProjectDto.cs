namespace TaskPilot.Api.Contracts.Projects;

using TaskPilot.Domain.Common.ValueObjects;

/// <summary>A project. Its key is immutable.</summary>
public sealed record ProjectDto
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public required string Key { get; init; }

    public required string Description { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required bool Archived { get; init; }

    public required bool HasRepository { get; init; }

    public Role Role { get; init; }

    public int MemberCount { get; init; }

    public int OpenTaskCount { get; init; }

    public int TotalTaskCount { get; init; }

    public DateTimeOffset? LastActivityAt { get; init; }
}
