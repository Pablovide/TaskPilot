namespace TaskPilot.Domain.Agents.Refinement;

public sealed record RefinementRoundsReadModel(IReadOnlyList<RefinementRound> Items, AnalystAvailabilityReadModel Analyst);
