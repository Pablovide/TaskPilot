using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.Queries;

public sealed record CommentReadModel(Guid Id, Guid TaskId, ActorKind AuthorKind, Guid? AuthorId, string AuthorDisplayName,
    string Body, DateTimeOffset CreatedAt, DateTimeOffset? EditedAt, Guid? ReplyTo);
