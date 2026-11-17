namespace TaskPilot.Domain.Tasks.Commands;

public sealed record AddCommentInput(Guid TaskId, string? Body, Guid? ReplyTo);
