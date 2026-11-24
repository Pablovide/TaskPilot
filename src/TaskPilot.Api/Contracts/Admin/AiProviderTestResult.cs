using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using TaskPilot.Domain.Agents.Providers;

namespace TaskPilot.Api.Contracts.Admin;

public sealed record AiProviderTestResult
{
    public required bool Ok { get; init; }

    public required ProviderKind Kind { get; init; }

    public required string Model { get; init; }

    [Range(0, int.MaxValue)]
    public required int LatencyMs { get; init; }

    // The contract types message as a string present only when ok is false, so a null is omitted, not written.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Message { get; init; }
}
