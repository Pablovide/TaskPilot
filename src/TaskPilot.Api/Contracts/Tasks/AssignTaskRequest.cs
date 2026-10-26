using System.ComponentModel.DataAnnotations;
using TaskPilot.Api.Contracts.Common;

namespace TaskPilot.Api.Contracts.Tasks;

public sealed record AssignTaskRequest
{
    public required ActorDto Assignee { get; init; }

    [StringLength(255)]
    public string? WorkingBranch { get; init; }

    [StringLength(4000)]
    public string? ContextNote { get; init; }

    [StringLength(4000)]
    public string? Instruction { get; init; }
}
