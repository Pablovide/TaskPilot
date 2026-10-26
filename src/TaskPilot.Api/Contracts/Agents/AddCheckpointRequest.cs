using System.ComponentModel.DataAnnotations;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Api.Contracts.Agents;

public sealed record AddCheckpointRequest
{
    public required CheckpointKind Kind { get; init; }

    [StringLength(4000, MinimumLength = 1)]
    public required string Note { get; init; }
}
