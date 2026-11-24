using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Common.Storage;

/// <summary>
/// Port for the bytes of task attachments (ADR 0087). The database keeps the metadata, this port keeps the content.
/// </summary>
public interface IAttachmentStorage
{
    /// <summary>
    /// Streams <paramref name="content"/> to storage under the key built from the three ids and returns the key and the bytes
    /// written. DECISION: a stream longer than <paramref name="maxBytes"/> throws <see cref="AttachmentSizeLimitExceededException"/>
    /// after the partial data is discarded (nothing is left under the key); the caller maps it to 413 Tasks.AttachmentTooLarge.
    /// Rejected: a typed failure value, because the cap is hit mid-stream and the caller must abort the request anyway.
    /// An empty stream is stored as zero bytes: the domain refuses it (Tasks.AttachmentInvalid) and the caller compensates.
    /// </summary>
    Task<StoredAttachment> SaveAsync(
        ProjectId projectId,
        TaskItemId taskId,
        AttachmentId attachmentId,
        Stream content,
        long maxBytes,
        CancellationToken cancellationToken = default);

    /// <summary>Opens the stored content for reading, or returns null when nothing is stored under the key.</summary>
    Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default);

    /// <summary>Removes the stored content. Compensation only (no attachment deletion in 3.4); idempotent.</summary>
    Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default);
}
