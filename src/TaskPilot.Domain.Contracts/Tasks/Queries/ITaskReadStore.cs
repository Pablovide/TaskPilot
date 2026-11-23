namespace TaskPilot.Domain.Tasks.Queries;

/// <summary>
/// Read port for the task detail page. Every method returns <c>null</c> when the task does not exist or the caller cannot
/// see its project, so the two cases are indistinguishable (ADR 0033).
/// </summary>
public interface ITaskReadStore
{
    Task<TaskDetailReadModel?> GetAsync(Guid taskId, Guid userId, bool isAdmin, CancellationToken cancellationToken);

    /// <summary>Comments oldest first, at most <paramref name="take"/> rows after <paramref name="skip"/>.</summary>
    Task<IReadOnlyList<CommentReadModel>?> ListCommentsAsync(Guid taskId, Guid userId, bool isAdmin, int skip, int take,
        CancellationToken cancellationToken);

    /// <summary>One comment with the same projection as <see cref="ListCommentsAsync"/>; <c>null</c> when the task or comment is missing or not visible.</summary>
    Task<CommentReadModel?> GetCommentAsync(Guid taskId, Guid commentId, Guid userId, bool isAdmin,
        CancellationToken cancellationToken);

    /// <summary>Activity newest first, at most <paramref name="take"/> rows after <paramref name="skip"/>.</summary>
    Task<IReadOnlyList<ActivityEntryReadModel>?> ListActivityAsync(Guid taskId, Guid userId, bool isAdmin, int skip, int take,
        CancellationToken cancellationToken);

    // DECISION: the attachment reads are default interface members so the three existing test doubles of this port keep
    // compiling untouched (they are not owned by this workstream); the real store overrides both. Rejected: a second port,
    // which needs a registration in a lead-only file.

    /// <summary>Attachments oldest first with the uploader's display name; <c>null</c> when the task is missing or not visible.</summary>
    Task<IReadOnlyList<AttachmentReadModel>?> ListAttachmentsAsync(Guid taskId, Guid userId, bool isAdmin,
        CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <summary>One attachment with the projection of <see cref="ListAttachmentsAsync"/>; <c>null</c> when the task or attachment is missing or not visible.</summary>
    Task<AttachmentReadModel?> GetAttachmentAsync(Guid taskId, Guid attachmentId, Guid userId, bool isAdmin,
        CancellationToken cancellationToken) => throw new NotSupportedException();
}
