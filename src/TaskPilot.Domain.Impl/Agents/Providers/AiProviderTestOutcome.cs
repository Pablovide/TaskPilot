namespace TaskPilot.Domain.Agents.Providers;

/// <summary>Result of TestAiProvider. <see cref="Message"/> is one of <see cref="AiProviderTestMessages"/> and only present when <see cref="Ok"/> is false.</summary>
public sealed record AiProviderTestOutcome(bool Ok, ProviderKind Kind, string Model, int LatencyMs, string? Message);
