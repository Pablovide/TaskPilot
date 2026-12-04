namespace TaskPilot.Api.Contracts.Agents;

/// <summary>The rounds of a task and whether the analyst can be queued now (task 3.6, C14).</summary>
public sealed record RefinementRoundList(IReadOnlyList<RefinementRoundDto> Items, AnalystAvailability Analyst);
