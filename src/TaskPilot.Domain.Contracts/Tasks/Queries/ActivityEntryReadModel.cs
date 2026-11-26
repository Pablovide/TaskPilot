using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Tasks.Activity;

namespace TaskPilot.Domain.Tasks.Queries;

public sealed record ActivityEntryReadModel(Guid Id, Guid TaskId, ActorKind ActorKind, Guid? ActorId, string ActorDisplayName,
    ActivityType Type, string Data, long? TokensIn, long? TokensOut, DateTimeOffset OccurredAt, string? Model, decimal? EstimatedCostUsd);
