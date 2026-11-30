using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace TaskPilot.Api.Contracts.Projects;

/// <summary>Body of LinkProjectRepository and UpdateProjectRepository. Credentials are write-only.</summary>
public sealed record RepositoryLinkRequest
{
    [StringLength(2048)]
    public required string Url { get; init; }

    [StringLength(255, MinimumLength = 1)]
    public required string DefaultBranch { get; init; }

    [RepositoryCredentialLength]
    public JsonElement Credentials { get; init; }
}

/// <summary>Validates the optional JSON credential while preserving Undefined versus explicit null.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class RepositoryCredentialLengthAttribute : ValidationAttribute
{
    public const int MaximumLength = 1024;

    public override bool IsValid(object? value) => value is JsonElement element
        ? element.ValueKind != JsonValueKind.String || element.GetString()!.Length <= MaximumLength
        : value is null;

    public override string FormatErrorMessage(string name) => $"The {name} field must be at most {MaximumLength} characters.";
}
