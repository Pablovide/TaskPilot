using TaskPilot.Api.Contracts.Common;

namespace TaskPilot.Api.Contracts.Tasks;

public sealed record CommentDto(
    Guid Id,
    Guid TaskId,
    ActorDto Author,
    string Body,
    DateTimeOffset CreatedAt,
    DateTimeOffset? EditedAt,
    Guid? ReplyTo,
    string AuthorDisplayName);
