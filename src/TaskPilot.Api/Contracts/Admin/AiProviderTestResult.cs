using System.ComponentModel.DataAnnotations;
using TaskPilot.Domain.Agents.Providers;

namespace TaskPilot.Api.Contracts.Admin;

public sealed record AiProviderTestResult
{
    public required bool Ok { get; init; }

    public required ProviderKind Kind { get; init; }

    public required string Model { get; init; }

    [Range(0, int.MaxValue)]
    public required int LatencyMs { get; init; }

    public string? Message { get; init; }
}
