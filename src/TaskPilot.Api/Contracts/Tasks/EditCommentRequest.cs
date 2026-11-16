using System.ComponentModel.DataAnnotations;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Api.Contracts.Tasks;

/// <summary>Merge patch whose only field, <c>body</c>, is required (an absent or null body is a 400).</summary>
public sealed record EditCommentRequest
{
    [StringLength(TaskItem.CommentBodyMaxLength, MinimumLength = 1)]
    public required string Body { get; init; }
}
