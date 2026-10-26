using System.ComponentModel.DataAnnotations;

namespace TaskPilot.Api.Contracts.Tasks;

public sealed record AddCommentRequest
{
    [MinLength(1)]
    public required string Body { get; init; }

    public Guid? ReplyTo { get; init; }
}
