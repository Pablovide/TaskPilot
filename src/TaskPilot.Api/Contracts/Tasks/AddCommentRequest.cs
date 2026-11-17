using System.ComponentModel.DataAnnotations;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Api.Contracts.Tasks;

public sealed record AddCommentRequest
{
    [MinLength(1)] // the maximum is Tasks.CommentBodyTooLong, answered by the service (review 1 #4)
    public required string Body { get; init; }

    public Guid? ReplyTo { get; init; }
}
