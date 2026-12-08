using System.ComponentModel.DataAnnotations;
using TaskPilot.Domain.Agents.Providers;

namespace TaskPilot.Api.Contracts.Admin;

public sealed record AiProvider
{
    public required ProviderKind Kind { get; init; }

    [StringLength(200, MinimumLength = 1)]
    public required string Model { get; init; }

    [StringLength(2048)]
    public required string? Endpoint { get; init; }

    public required bool HasApiKey { get; init; }

    [Range(1, int.MaxValue)]
    public required int MaxTokensPerRun { get; init; }

    public required CredentialKind? CredentialKind { get; init; }

    public required decimal? MaxUsdPerCall { get; init; }

    public required Guid UpdatedBy { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }
}
