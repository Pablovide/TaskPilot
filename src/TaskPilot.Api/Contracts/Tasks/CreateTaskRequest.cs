using System.ComponentModel.DataAnnotations;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Api.Contracts.Tasks;

public sealed record CreateTaskRequest
{
    [StringLength(TaskItem.TitleMaxLength, MinimumLength = 1)]
    public required string Title { get; init; }

    [StringLength(TaskItem.DescriptionMaxLength)]
    public string? Description { get; init; }
}
