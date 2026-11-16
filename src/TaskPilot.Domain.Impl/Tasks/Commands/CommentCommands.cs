using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Tasks.Queries;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Commands;

/// <summary>
/// AddComment and EditComment (K10): guard, domain command, atomic save, re-read through the comment read port.
/// DECISION: <c>now</c> is a parameter supplied by the caller (the controller reads <see cref="TimeProvider"/>), like
/// AuthService does, because the convention test DomainNeverReadsTheSystemClock forbids any TimeProvider read in the Domain
/// assemblies and K2's "service takes a TimeProvider" would break it. Rejected: editing the convention test (not owned).
/// </summary>
public sealed class CommentCommands(TaskWriteGuard guard, ITaskReadStore readStore)
{
    // DECISION: the limit (TaskItem.CommentBodyMaxLength, 10000) is enforced here as well as by the request DTO, so the
    // service is correct for any caller; the same check serves AddComment and EditComment. It is applied to the trimmed
    // body, like the stored value. An empty body is left to the domain (Tasks.CommentBodyRequired).
    public static readonly DomainError BodyTooLong = DomainError.Validation(
        "Tasks.CommentBodyTooLong", $"A comment body can have at most {TaskItem.CommentBodyMaxLength} characters.");

    public Task<Result<CommentReadModel>> AddAsync(CommandUser user, AddCommentInput input, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(input);

        if (IsTooLong(input.Body))
        {
            return Task.FromResult(Result.Failure<CommentReadModel>(BodyTooLong));
        }

        return guard.RunAppendOnlyAsync(async ct =>
        {
            var loaded = await guard.LoadAsync(TaskItemId.From(input.TaskId), expectedVersion: null, ct);
            if (loaded.IsFailure)
            {
                return Result.Failure<CommentReadModel>(loaded.Error);
            }

            // DECISION: an unknown replyTo keeps the domain's answer, 404 Tasks.CommentNotFound (the contract already lists 404
            // on AddComment); rejected: 400 errors["replyTo"], which would need a second error code for the same rule.
            var added = loaded.Value.Task.AddComment(
                user.Actor, input.Body, input.ReplyTo is { } parent ? CommentId.From(parent) : null, now);
            if (added.IsFailure)
            {
                return Result.Failure<CommentReadModel>(added.Error);
            }

            var saved = await guard.SaveAsync(loaded.Value, expectedVersion: null, ct);
            return saved.IsFailure
                ? Result.Failure<CommentReadModel>(saved.Error)
                : await ReadAsync(user, input.TaskId, added.Value.Id.Value, ct);
        }, cancellationToken);
    }

    public async Task<Result<CommentReadModel>> EditAsync(
        CommandUser user, EditCommentInput input, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(input);

        var loaded = await guard.LoadAsync(TaskItemId.From(input.TaskId), input.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<CommentReadModel>(loaded.Error);
        }

        if (IsTooLong(input.Body))
        {
            return Result.Failure<CommentReadModel>(BodyTooLong);
        }

        var edited = loaded.Value.Task.EditComment(CommentId.From(input.CommentId), user.Actor, input.Body, now);
        if (edited.IsFailure)
        {
            return Result.Failure<CommentReadModel>(edited.Error);
        }

        var saved = await guard.SaveAsync(loaded.Value, input.ExpectedVersion, cancellationToken);
        return saved.IsFailure
            ? Result.Failure<CommentReadModel>(saved.Error)
            : await ReadAsync(user, input.TaskId, input.CommentId, cancellationToken);
    }

    private static bool IsTooLong(string? body) => body is not null && body.Trim().Length > TaskItem.CommentBodyMaxLength;

    private async Task<Result<CommentReadModel>> ReadAsync(CommandUser user, Guid taskId, Guid commentId, CancellationToken ct)
    {
        var comment = await readStore.GetCommentAsync(taskId, commentId, user.UserId.Value, user.IsAdmin, ct);
        return comment is null ? Result.Failure<CommentReadModel>(TaskErrors.CommentNotFound) : Result.Success(comment);
    }
}
