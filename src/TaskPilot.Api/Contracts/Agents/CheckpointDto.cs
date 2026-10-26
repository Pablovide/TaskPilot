using System.ComponentModel.DataAnnotations;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Api.Contracts.Agents;

public sealed record CheckpointDto(
    Guid Id,
    CheckpointKind Kind,
    [property: StringLength(4000)] string Note,
    ActorDto Author,
    DateTimeOffset At);
