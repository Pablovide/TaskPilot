namespace TaskPilot.Api.Contracts.Agents;

public sealed record CheckpointList(IReadOnlyList<CheckpointDto> Items);
