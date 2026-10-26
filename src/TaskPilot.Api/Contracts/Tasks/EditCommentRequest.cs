using System.ComponentModel.DataAnnotations;

namespace TaskPilot.Api.Contracts.Tasks;

public sealed record EditCommentRequest
{
    [MinLength(1)]
    public required string Body { get; init; }
}
