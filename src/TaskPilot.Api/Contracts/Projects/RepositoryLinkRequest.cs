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

    [RepositoryCredential]
    public JsonElement Credentials { get; init; }

    /// <summary>Absent or null: off when linking, unchanged when updating (ADR 0164).</summary>
    public bool? AllowAgentPush { get; init; }
}

/// <summary>
/// Validates the optional JSON credential while preserving Undefined versus explicit null. Only an absent value, null or a
/// string is accepted: another kind must not be read as "remove the stored token" (review 1 R1-04).
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class RepositoryCredentialAttribute : ValidationAttribute
{
    public const int MaximumLength = 1024;

    public override bool IsValid(object? value) => value is JsonElement element
        ? element.ValueKind switch
        {
            JsonValueKind.Undefined or JsonValueKind.Null => true,
            JsonValueKind.String => element.GetString()!.Length <= MaximumLength,
            _ => false,
        }
        : value is null;

    public override string FormatErrorMessage(string name) =>
        $"The {name} field must be a string of at most {MaximumLength} characters, or null.";
}
