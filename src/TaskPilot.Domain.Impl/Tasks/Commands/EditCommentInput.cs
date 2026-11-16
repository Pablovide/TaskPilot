namespace TaskPilot.Domain.Tasks.Commands;

public sealed record EditCommentInput(Guid TaskId, Guid CommentId, string? Body, long ExpectedVersion);
