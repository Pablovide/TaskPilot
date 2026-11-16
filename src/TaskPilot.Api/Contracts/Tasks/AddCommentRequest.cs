using System.ComponentModel.DataAnnotations;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Api.Contracts.Tasks;

public sealed record AddCommentRequest
{
    [StringLength(TaskItem.CommentBodyMaxLength, MinimumLength = 1)]
    public required string Body { get; init; }

    public Guid? ReplyTo { get; init; }
}
