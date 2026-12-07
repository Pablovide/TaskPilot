using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Storage;
using TaskPilot.Domain.Tasks.Queries;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tests.Tasks.Commands.Fakes;

/// <summary>In-memory <see cref="IAttachmentStorage"/>: <see cref="Files"/> is the store, <see cref="Deleted"/> the keys compensation removed.</summary>
internal sealed class FakeAttachmentStorage : IAttachmentStorage
{
    public Dictionary<string, byte[]> Files { get; } = [];

    public List<string> Deleted { get; } = [];

    public int SaveCalls { get; private set; }

    public async Task<StoredAttachment> SaveAsync(
        ProjectId projectId, TaskItemId taskId, AttachmentId attachmentId, Stream content, long maxBytes,
        CancellationToken cancellationToken = default)
    {
        SaveCalls++;
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length > maxBytes)
        {
            throw new AttachmentSizeLimitExceededException();
        }

        var key = AttachmentStorageKey.Create(projectId, taskId, attachmentId);
        Files[key] = buffer.ToArray();
        return new StoredAttachment(key, buffer.Length);
    }

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default) =>
        Task.FromResult<Stream?>(Files.TryGetValue(storageKey, out var bytes) ? new MemoryStream(bytes) : null);

    public Task<IReadOnlyList<StoredAttachmentKey>> ListKeysAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<StoredAttachmentKey>>([.. Files.Keys.Select(k => new StoredAttachmentKey(k, DateTimeOffset.UnixEpoch))]);

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        Files.Remove(storageKey);
        Deleted.Add(storageKey);
        return Task.CompletedTask;
    }
}

/// <summary>
/// <see cref="ITaskReadStore"/> that serves only the attachment reads, from the aggregates the test holds. Everything else is unused.
/// </summary>
internal sealed class AttachmentReadStore(FakeTaskItemRepository tasks, Func<Guid, bool>? visible = null) : ITaskReadStore
{
    public Task<TaskDetailReadModel?> GetAsync(Guid taskId, Guid userId, bool isAdmin, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<CommentReadModel>?> ListCommentsAsync(
        Guid taskId, Guid userId, bool isAdmin, int skip, int take, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<CommentReadModel?> GetCommentAsync(
        Guid taskId, Guid commentId, Guid userId, bool isAdmin, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<ActivityEntryReadModel>?> ListActivityAsync(
        Guid taskId, Guid userId, bool isAdmin, int skip, int take, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<AttachmentReadModel>?> ListAttachmentsAsync(
        Guid taskId, Guid userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var task = tasks.Items.FirstOrDefault(t => t.Id.Value == taskId);
        if (task is null || !(visible?.Invoke(taskId) ?? true))
        {
            return Task.FromResult<IReadOnlyList<AttachmentReadModel>?>(null);
        }

        return Task.FromResult<IReadOnlyList<AttachmentReadModel>?>(task.Attachments.OrderBy(a => a.UploadedAt)
            .Select(a => new AttachmentReadModel(a.Id.Value, taskId, a.FileName, a.ContentType, a.SizeBytes, a.UploadedBy.Value,
                "Uploader", a.UploadedAt)).ToList());
    }

    public async Task<AttachmentReadModel?> GetAttachmentAsync(
        Guid taskId, Guid attachmentId, Guid userId, bool isAdmin, CancellationToken cancellationToken) =>
        (await ListAttachmentsAsync(taskId, userId, isAdmin, cancellationToken))?.FirstOrDefault(a => a.Id == attachmentId);
}
