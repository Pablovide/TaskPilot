using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.Storage;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Tasks.Queries;
using TaskPilot.Domain.Tasks.TaskItems;

namespace TaskPilot.Domain.Tasks.Commands;

/// <summary>
/// UploadAttachment, ListAttachments and DownloadAttachment (A5, C3, C11, C12, ADR 0090). Upload is append-only (no If-Match, ADR 0039):
/// guard load first, then stream to storage, then the domain command, then the save, with compensation of the stored file on every
/// path that does not end in a committed attachment row.
/// </summary>
public sealed partial class AttachmentCommands(
    TaskWriteGuard guard, IAttachmentStorage storage, ITaskReadStore readStore, AttachmentLimits limits,
    IOptimisticUnitOfWork unitOfWork, ITaskItemRepository tasks)
{
    public const string DefaultContentType = "application/octet-stream";

    private const int MaxContentTypeLength = 255;

    /// <param name="declaredLength">The declared length of the file part when the transport knows it; refused above the limit before any byte is read.</param>
    public async Task<Result<AttachmentReadModel>> UploadAsync(
        Guid taskId,
        string? fileName,
        string? contentType,
        Stream content,
        long? declaredLength,
        CommandUser user,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(user);

        StoredAttachment? stored = null;
        AttachmentId? attachmentId = null;
        // Review 1 R1-01: once the row is committed the file belongs to it; a failure after that point (the re-read, a client abort)
        // must never delete it, or the attachment would list and then answer AttachmentContentMissing forever.
        var committed = false;
        try
        {
            var result = await guard.RunAppendOnlyAsync(async ct =>
            {
                // The guard comes first: an inaccessible task answers 404 and an archived project 409 before storage is touched.
                var loaded = await guard.LoadAsync(TaskItemId.From(taskId), expectedVersion: null, ct);
                if (loaded.IsFailure)
                {
                    return Result.Failure<AttachmentReadModel>(loaded.Error);
                }

                var name = AttachmentFileName.Sanitise(fileName);
                if (name is null)
                {
                    return Result.Failure<AttachmentReadModel>(TaskErrors.AttachmentInvalid);
                }

                if (declaredLength is { } declared && declared > limits.MaxSizeBytes)
                {
                    return Result.Failure<AttachmentReadModel>(TaskErrors.AttachmentTooLarge);
                }

                // DECISION: the stream cannot be read twice, so the file is stored once, on the first attempt that passes the guard; an
                // append-only retry (version race on the task row) reloads the task and re-uses the stored file under the same id and
                // key. The outer failure path deletes it, so no attempt can leave an orphan.
                // Rejected: storing a new copy per attempt (needs a re-readable stream and leaves more to compensate).
                if (stored is null)
                {
                    var newId = AttachmentId.New();
                    try
                    {
                        stored = await storage.SaveAsync(
                            loaded.Value.Project.Id, loaded.Value.Task.Id, newId, content, limits.MaxSizeBytes, ct);
                        attachmentId = newId;
                    }
                    catch (AttachmentSizeLimitExceededException)
                    {
                        return Result.Failure<AttachmentReadModel>(TaskErrors.AttachmentTooLarge);
                    }
                }

                var added = loaded.Value.Task.AddAttachment(
                    attachmentId!.Value, name, NormaliseContentType(contentType), stored.BytesWritten, limits.MaxSizeBytes,
                    stored.StorageKey, user.UserId, now);
                if (added.IsFailure)
                {
                    return Result.Failure<AttachmentReadModel>(added.Error);
                }

                var saved = await guard.SaveAsync(loaded.Value, expectedVersion: null, ct);
                if (saved.IsFailure)
                {
                    return Result.Failure<AttachmentReadModel>(saved.Error);
                }

                committed = true;
                var read = await readStore.GetAttachmentAsync(taskId, attachmentId.Value.Value, user.UserId.Value, user.IsAdmin, ct);
                return read is null
                    ? Result.Failure<AttachmentReadModel>(TaskErrors.AttachmentNotFound)
                    : Result.Success(read);
            }, cancellationToken);

            if (result.IsFailure && !committed)
            {
                await CompensateAsync(stored);
            }

            return result;
        }
        catch
        {
            if (!committed)
            {
                await CompensateAsync(stored);
            }

            throw;
        }
    }

    public async Task<Result<IReadOnlyList<AttachmentReadModel>>> ListAsync(
        Guid taskId, CommandUser user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        var rows = await readStore.ListAttachmentsAsync(taskId, user.UserId.Value, user.IsAdmin, cancellationToken);
        return rows is null
            ? Result.Failure<IReadOnlyList<AttachmentReadModel>>(TaskErrors.NotFound)
            : Result.Success(rows);
    }

    public async Task<Result<string>> RemoveAsync(Guid taskId, Guid attachmentId, long expectedVersion, CommandUser user,
        DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var loaded = await guard.LoadIfMatchBeforeArchivedAsync(TaskItemId.From(taskId), expectedVersion, cancellationToken);
        if (loaded.IsFailure) return Result.Failure<string>(loaded.Error);
        var removed = loaded.Value.Task.RemoveAttachment(AttachmentId.From(attachmentId), user.Actor, now);
        if (removed.IsFailure) return Result.Failure<string>(removed.Error);
        await tasks.UpdateAsync(loaded.Value.Task, cancellationToken);
        var saved = await unitOfWork.SaveCheckedAsync(cancellationToken);
        if (saved.IsFailure) return Result.Failure<string>(saved.Error);
        return Result.Success(removed.Value.StorageKey);
    }

    /// <summary>
    /// DECISION: the download goes through the project access guard (not a read-store visibility filter): the aggregate it loads
    /// already holds the storage key, which no read model exposes, and the guard answers 404 for an inaccessible task exactly like the
    /// writes. It reads an archived project too (reads stay open). Coverage: <c>Guard</c>. The caller disposes the stream.
    /// A stored file that is gone, or a key that cannot be opened, is <see cref="TaskErrors.AttachmentContentMissing"/>; the Api logs
    /// it at Warning (the Domain assemblies have no logging dependency).
    /// </summary>
    public async Task<Result<AttachmentDownload>> OpenDownloadAsync(
        Guid taskId, Guid attachmentId, CancellationToken cancellationToken = default)
    {
        var accessible = await guard.Access.GetTaskAsync(TaskItemId.From(taskId), cancellationToken);
        if (accessible.IsFailure)
        {
            return Result.Failure<AttachmentDownload>(accessible.Error);
        }

        var id = AttachmentId.From(attachmentId);
        var attachment = accessible.Value.Task.Attachments.FirstOrDefault(a => a.Id == id);
        if (attachment is null)
        {
            return Result.Failure<AttachmentDownload>(TaskErrors.AttachmentNotFound);
        }

        Stream? stream;
        try
        {
            stream = await storage.OpenReadAsync(attachment.StorageKey, cancellationToken);
        }
        catch (ArgumentException)
        {
            stream = null;
        }

        return stream is null
            ? Result.Failure<AttachmentDownload>(TaskErrors.AttachmentContentMissing)
            : Result.Success(new AttachmentDownload(stream, attachment.FileName, attachment.ContentType, attachment.SizeBytes));
    }

    // The part's content type is client supplied: anything that is not a plain "type/subtype" of a sane length is stored as
    // application/octet-stream (it is replayed in the Content-Type header of every download).
    private static string NormaliseContentType(string? contentType)
    {
        var value = contentType?.Trim();
        return string.IsNullOrEmpty(value) || value.Length > MaxContentTypeLength || !value.Contains('/') || value.Any(char.IsControl)
            ? DefaultContentType
            : value;
    }

    private async Task CompensateAsync(StoredAttachment? stored)
    {
        if (stored is null)
        {
            return;
        }

        try
        {
            // Never cancelled: the request may already be aborted, which is exactly when the file must still go.
            await storage.DeleteAsync(stored.StorageKey, CancellationToken.None);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // DECISION: a failed compensation must not hide the real answer (404, 409, 413 or the original exception). The orphan is
            // unreachable (no row, no listing) and its key unique; recorded in ADR 0090 as a known limit. Rejected: rethrowing.
        }
    }
}
