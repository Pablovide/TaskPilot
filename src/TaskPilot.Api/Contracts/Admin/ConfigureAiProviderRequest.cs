using System.ComponentModel.DataAnnotations;
using TaskPilot.Domain.Agents.Providers;

namespace TaskPilot.Api.Contracts.Admin;

public sealed record ConfigureAiProviderRequest
{
    [EnumDataType(typeof(ProviderKind))]
    public required ProviderKind Kind { get; init; }

    [StringLength(200, MinimumLength = 1)]
    public required string Model { get; init; }

    [StringLength(2048)]
    public string? Endpoint { get; init; }

    // The write-only credential: an API key or an OAuth token, depending on CredentialKind.
    // Printable ASCII only (real keys are): one byte per character, so the base64 ciphertext of 2000 characters fits its column.
    [StringLength(2000, MinimumLength = 1)]
    [RegularExpression("^[!-~]+$", ErrorMessage = "The API key can only contain printable ASCII characters, without spaces.")]
    public string? ApiKey { get; init; }

    [Range(1, int.MaxValue)]
    public required int MaxTokensPerRun { get; init; }

    [EnumDataType(typeof(CredentialKind))]
    public CredentialKind? CredentialKind { get; init; }

    // No [Range]: the domain answers Agents.MaxUsdInvalid.
    public decimal? MaxUsdPerCall { get; init; }
}
