using System.ComponentModel.DataAnnotations;

namespace TaskPilot.Api.Contracts.Projects;

/// <summary>Body of CreateProject.</summary>
public sealed record CreateProjectRequest
{
    [StringLength(100, MinimumLength = 1)]
    public required string Name { get; init; }

    [RegularExpression("^[A-Z]{2,10}$")]
    public required string Key { get; init; }

    [StringLength(4000)]
    public string? Description { get; init; }
}
