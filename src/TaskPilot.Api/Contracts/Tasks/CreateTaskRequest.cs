using System.ComponentModel.DataAnnotations;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Api.Contracts.Tasks;

public sealed record CreateTaskRequest
{
    [MinLength(1)] // the maximum (TaskItem.TitleMaxLength) is the domain's Tasks.TitleTooLong (review 1 #4)
    public required string Title { get; init; }

    public string? Description { get; init; }
}
