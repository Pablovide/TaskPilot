using System.ComponentModel.DataAnnotations;

namespace TaskPilot.Api.Contracts.Projects;

/// <summary>Body of LinkProjectRepository and UpdateProjectRepository. Credentials are write-only.</summary>
public sealed record RepositoryLinkRequest
{
    [StringLength(2048)]
    public required string Url { get; init; }

    [StringLength(255, MinimumLength = 1)]
    public required string DefaultBranch { get; init; }

    [StringLength(1024, MinimumLength = 1)]
    public string? Credentials { get; init; }
}
