namespace TaskPilot.Domain.Agents.Providers;

/// <summary>Outcome of ConfigureAiProvider: the saved configuration and whether this call created it (201) or replaced it (200).</summary>
public sealed record ConfigureAiProviderOutcome(AiProviderReadModel Provider, bool Created);
