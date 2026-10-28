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

    /// <summary>Activity newest first, at most <paramref name="take"/> rows after <paramref name="skip"/>.</summary>
    Task<IReadOnlyList<ActivityEntryReadModel>?> ListActivityAsync(Guid taskId, Guid userId, bool isAdmin, int skip, int take,
        CancellationToken cancellationToken);
}
