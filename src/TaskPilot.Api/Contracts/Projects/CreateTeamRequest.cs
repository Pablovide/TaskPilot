using System.ComponentModel.DataAnnotations;

namespace TaskPilot.Api.Contracts.Projects;

/// <summary>Body of CreateTeam.</summary>
public sealed record CreateTeamRequest
{
    [StringLength(100, MinimumLength = 1)]
    public required string Name { get; init; }
}
