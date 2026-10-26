namespace TaskPilot.Api.Contracts.Agents;

public sealed record TaskSummaryList(IReadOnlyList<TaskSummaryDto> Items);
