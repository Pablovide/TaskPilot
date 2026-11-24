using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Api.Contracts.Common;

namespace TaskPilot.Api.Contracts.Tasks;

public sealed record ActivityEntryDto(
    Guid Id,
    Guid TaskId,
    ActorDto Actor,
    ActivityType Type,
    string Data,
    TokenUsageDto? TokenUsage,
    DateTimeOffset OccurredAt,
    string ActorDisplayName,
    string? Model,
    decimal? EstimatedCostUsd);
