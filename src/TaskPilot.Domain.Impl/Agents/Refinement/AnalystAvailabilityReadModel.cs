namespace TaskPilot.Domain.Agents.Refinement;

public sealed record AnalystAvailabilityReadModel(bool CanQueue, string? Reason, Guid? ActiveRunId, int RoundsUsed, int MaxRounds);
