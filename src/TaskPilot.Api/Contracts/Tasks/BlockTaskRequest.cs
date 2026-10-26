using System.ComponentModel.DataAnnotations;

namespace TaskPilot.Api.Contracts.Tasks;

public sealed record BlockTaskRequest
{
    [StringLength(1000, MinimumLength = 1)]
    public required string Reason { get; init; }
}
