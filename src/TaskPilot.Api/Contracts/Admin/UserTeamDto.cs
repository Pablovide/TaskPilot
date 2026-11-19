using System.ComponentModel.DataAnnotations;

namespace TaskPilot.Api.Contracts.Admin;

/// <summary>The contract's <c>UserTeam</c>: a team the user belongs to.</summary>
public sealed record UserTeamDto
{
    public required Guid Id { get; init; }

    [StringLength(100, MinimumLength = 1)]
    public required string Name { get; init; }
}
