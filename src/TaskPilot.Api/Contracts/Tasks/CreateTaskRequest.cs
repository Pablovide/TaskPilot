using System.ComponentModel.DataAnnotations;

namespace TaskPilot.Api.Contracts.Tasks;

public sealed record CreateTaskRequest
{
    [StringLength(200, MinimumLength = 1)]
    public required string Title { get; init; }

    public string? Description { get; init; }
}
