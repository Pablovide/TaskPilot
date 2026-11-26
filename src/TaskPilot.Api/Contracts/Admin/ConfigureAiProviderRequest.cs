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

    [StringLength(2000, MinimumLength = 1)]
    public string? ApiKey { get; init; }

    [Range(1, int.MaxValue)]
    public required int MaxTokensPerRun { get; init; }
}
