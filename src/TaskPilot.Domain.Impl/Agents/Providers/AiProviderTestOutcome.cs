namespace TaskPilot.Domain.Agents.Providers;

/// <summary>Result of TestAiProvider. On failure <see cref="Message"/> is one of <see cref="AiProviderTestMessages"/>; on success it is null, or names the provider's runtime (ADR 0150).</summary>
public sealed record AiProviderTestOutcome(bool Ok, ProviderKind Kind, string Model, int LatencyMs, string? Message);
